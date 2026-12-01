using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SiteConstructor.Web.Data;

namespace SiteConstructor.Web.Admin;

public static class AdminAuth
{
    public const string Scheme = "SiteAdmin";
    public const string LoginPath = "/admin/login";
    public const string LogoutPath = "/admin/logout";
    public const string FirstRunPath = "/admin/first-run";
}

public sealed record EditorRow(int Id, string Login, string DisplayName, bool IsActive, DateTime CreatedAt, DateTime? LastLoginAt);

/// <summary>Учётные записи редакторов: пароль — хеш PasswordHasher (PBKDF2 с солью). Все редакторы равноправны.</summary>
public sealed class EditorAccounts(IDbContextFactory<SiteDbContext> dbFactory, TimeProvider clock)
{
    public const int MinPasswordLength = 8;
    private static readonly PasswordHasher<Editor> Hasher = new();

    public async Task<bool> AnyAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Editors.AnyAsync();
    }

    public static string? ValidatePassword(string password) =>
        password.Length < MinPasswordLength ? $"Пароль — не короче {MinPasswordLength} символов." : null;

    public async Task<int> CreateAsync(string login, string displayName, string password)
    {
        login = login.Trim().ToLowerInvariant();
        if (login.Length is < 3 or > 100) throw new ArgumentException("Логин — от 3 до 100 символов.");
        if (ValidatePassword(password) is { } e) throw new ArgumentException(e);
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await db.Editors.AnyAsync(x => x.Login == login)) throw new ArgumentException("Такой логин уже есть.");
        var editor = new Editor
        {
            Login = login, DisplayName = string.IsNullOrWhiteSpace(displayName) ? login : displayName.Trim(),
            CreatedAt = clock.GetUtcNow().UtcDateTime, IsActive = true,
        };
        editor.PasswordHash = Hasher.HashPassword(editor, password);
        db.Editors.Add(editor);
        await db.SaveChangesAsync();
        return editor.Id;
    }

    /// <summary>Первый редактор — только пока их нет совсем (страница первого запуска).</summary>
    public async Task<int?> CreateFirstAsync(string login, string displayName, string password)
    {
        if (await AnyAsync()) return null;
        return await CreateAsync(login, displayName, password);
    }

    public async Task<Editor?> CheckAsync(string login, string password)
    {
        login = login.Trim().ToLowerInvariant();
        await using var db = await dbFactory.CreateDbContextAsync();
        var editor = await db.Editors.FirstOrDefaultAsync(x => x.Login == login && x.IsActive);
        if (editor is null) return null;
        var result = Hasher.VerifyHashedPassword(editor, editor.PasswordHash, password);
        if (result == PasswordVerificationResult.Failed) return null;
        if (result == PasswordVerificationResult.SuccessRehashNeeded) editor.PasswordHash = Hasher.HashPassword(editor, password);
        editor.LastLoginAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync();
        return editor;
    }

    public async Task<bool> IsActiveAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Editors.AnyAsync(x => x.Id == id && x.IsActive);
    }

    public async Task<List<EditorRow>> ListAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Editors.AsNoTracking().OrderBy(x => x.Login)
            .Select(x => new EditorRow(x.Id, x.Login, x.DisplayName, x.IsActive, x.CreatedAt, x.LastLoginAt)).ToListAsync();
    }

    public async Task SetPasswordAsync(int id, string password)
    {
        if (ValidatePassword(password) is { } e) throw new ArgumentException(e);
        await using var db = await dbFactory.CreateDbContextAsync();
        var editor = await db.Editors.FirstAsync(x => x.Id == id);
        editor.PasswordHash = Hasher.HashPassword(editor, password);
        await db.SaveChangesAsync();
    }

    public async Task SetActiveAsync(int id, bool active, int currentEditorId)
    {
        if (id == currentEditorId && !active) throw new ArgumentException("Нельзя отключить самого себя.");
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!active && await db.Editors.CountAsync(x => x.IsActive) <= 1) throw new ArgumentException("Должен остаться хотя бы один активный редактор.");
        await db.Editors.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, active));
    }

    /// <summary>Сброс пароля из командной строки (если забыли): SiteConstructor.Web reset-password логин пароль.</summary>
    public async Task<bool> ResetFromCliAsync(string login, string password)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var editor = await db.Editors.FirstOrDefaultAsync(x => x.Login == login.ToLowerInvariant());
        if (editor is null)
        {
            await CreateAsync(login, login, password);
            return true;
        }
        if (ValidatePassword(password) is { } e) throw new ArgumentException(e);
        editor.PasswordHash = Hasher.HashPassword(editor, password);
        editor.IsActive = true;
        await db.SaveChangesAsync();
        return true;
    }

    public static ClaimsPrincipal Principal(Editor editor) => new(new ClaimsIdentity(
    [
        new Claim(ClaimTypes.NameIdentifier, editor.Id.ToString()),
        new Claim(ClaimTypes.Name, editor.DisplayName),
        new Claim("login", editor.Login),
    ], AdminAuth.Scheme));
}

/// <summary>Защита входа от перебора: после 5 неудач с адреса — пауза 5 минут.</summary>
public sealed class LoginThrottle(TimeProvider clock)
{
    private readonly ConcurrentDictionary<string, (int Fails, DateTimeOffset Until)> _state = new();

    public bool IsBlocked(string key) => _state.TryGetValue(key, out var s) && s.Fails >= 5 && s.Until > clock.GetUtcNow();

    public void Fail(string key) => _state.AddOrUpdate(key, _ => (1, clock.GetUtcNow().AddMinutes(5)),
        (_, s) => (s.Until < clock.GetUtcNow() ? 1 : s.Fails + 1, clock.GetUtcNow().AddMinutes(5)));

    public void Success(string key) => _state.TryRemove(key, out _);
}
