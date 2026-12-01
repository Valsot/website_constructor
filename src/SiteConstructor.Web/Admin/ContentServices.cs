using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SiteConstructor.Web.Blocks;
using SiteConstructor.Web.Data;

namespace SiteConstructor.Web.Site;

/// <summary>Настройки сайта и тема (одна строка site.Settings).</summary>
public sealed class SettingsService(IDbContextFactory<SiteDbContext> dbFactory, SiteCache cache, TimeProvider clock)
{
    public async Task<(SiteSettings Settings, ThemeSettings Theme, DateTime? UpdatedAt, string? UpdatedBy)> GetAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync();
        return (SiteStore.ReadJson<SiteSettings>(row?.SettingsJson), SiteStore.ReadJson<ThemeSettings>(row?.ThemeJson), row?.UpdatedAt, row?.UpdatedBy);
    }

    public async Task SaveAsync(SiteSettings? settings, ThemeSettings? theme, string? by)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var row = await db.Settings.FirstOrDefaultAsync();
        if (row is null)
        {
            row = new SiteSettingsRow();
            db.Settings.Add(row);
        }
        if (settings is not null) row.SettingsJson = JsonSerializer.Serialize(settings, BlockTypes.Json);
        if (theme is not null) row.ThemeJson = JsonSerializer.Serialize(theme, BlockTypes.Json);
        row.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        row.UpdatedBy = by;
        await db.SaveChangesAsync();
        cache.Invalidate();
    }
}

public sealed record ArticleRow(int Id, string Slug, string Title, DateOnly PublishedOn, bool IsPublished, DateTime UpdatedAt);

/// <summary>Статьи (раздел /articles).</summary>
public sealed partial class ArticleService(IDbContextFactory<SiteDbContext> dbFactory, SiteCache cache, TimeProvider clock)
{
    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex SlugPattern();

    public async Task<List<ArticleRow>> ListAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Articles.AsNoTracking().OrderByDescending(a => a.PublishedOn).ThenByDescending(a => a.Id)
            .Select(a => new ArticleRow(a.Id, a.Slug, a.Title, a.PublishedOn, a.IsPublished, a.UpdatedAt)).ToListAsync();
    }

    public async Task<Article?> GetAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Articles.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id);
    }

    public static string? Validate(Article a)
    {
        if (string.IsNullOrWhiteSpace(a.Title)) return "Укажите заголовок.";
        if (!SlugPattern().IsMatch(a.Slug) || a.Slug.Length > 150) return "Адрес статьи: латиница в нижнем регистре, цифры и дефис (например, nalog-na-imushchestvo).";
        if (a.ReadMinutes is < 1 or > 120) return "Время чтения — от 1 до 120 минут.";
        return null;
    }

    public async Task<int> SaveAsync(Article input)
    {
        input.Slug = input.Slug.Trim().ToLowerInvariant();
        if (Validate(input) is { } error) throw new ArgumentException(error);
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await db.Articles.AnyAsync(a => a.Slug == input.Slug && a.Id != input.Id)) throw new ArgumentException("Статья с таким адресом уже есть.");
        var now = clock.GetUtcNow().UtcDateTime;
        var a = input.Id == 0 ? null : await db.Articles.FirstOrDefaultAsync(x => x.Id == input.Id);
        if (a is null)
        {
            a = new Article { CreatedAt = now };
            db.Articles.Add(a);
        }
        a.Slug = input.Slug;
        a.Title = Cut(input.Title.Trim(), 300);
        a.Excerpt = Cut(input.Excerpt.Trim(), 1000);
        a.Lead = Cut(input.Lead.Trim(), 2000);
        a.Body = input.Body;
        a.CoverImage = Cut(input.CoverImage, 300);
        a.PublishedOn = input.PublishedOn;
        a.ReadMinutes = input.ReadMinutes;
        a.IsPublished = input.IsPublished;
        a.SeoDescription = Cut(input.SeoDescription.Trim(), 500);
        a.UpdatedAt = now;
        await db.SaveChangesAsync();
        cache.Invalidate();
        return a.Id;
    }

    public async Task DeleteAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.Articles.Where(a => a.Id == id).ExecuteDeleteAsync();
        cache.Invalidate();
    }

    /// <summary>Транслитерация заголовка в адрес: «Налог на имущество» → nalog-na-imushchestvo.</summary>
    public static string Slugify(string title)
    {
        var map = new Dictionary<char, string>
        {
            ['а'] = "a", ['б'] = "b", ['в'] = "v", ['г'] = "g", ['д'] = "d", ['е'] = "e", ['ё'] = "e", ['ж'] = "zh", ['з'] = "z", ['и'] = "i",
            ['й'] = "y", ['к'] = "k", ['л'] = "l", ['м'] = "m", ['н'] = "n", ['о'] = "o", ['п'] = "p", ['р'] = "r", ['с'] = "s", ['т'] = "t",
            ['у'] = "u", ['ф'] = "f", ['х'] = "kh", ['ц'] = "ts", ['ч'] = "ch", ['ш'] = "sh", ['щ'] = "shch", ['ъ'] = "", ['ы'] = "y", ['ь'] = "",
            ['э'] = "e", ['ю'] = "yu", ['я'] = "ya",
        };
        var sb = new System.Text.StringBuilder();
        foreach (var ch in title.ToLowerInvariant())
        {
            if (map.TryGetValue(ch, out var s)) sb.Append(s);
            else if (ch is >= 'a' and <= 'z' or >= '0' and <= '9') sb.Append(ch);
            else sb.Append('-');
        }
        var slug = Regex.Replace(sb.ToString(), "-+", "-").Trim('-');
        return slug.Length > 80 ? slug[..80].TrimEnd('-') : slug;
    }

    private static string Cut(string s, int max) => s.Length <= max ? s : s[..max];
}

public sealed record LeadInput(string Name, string Phone, string Email, string Message, string SourcePage);

/// <summary>Заявки с формы сайта.</summary>
public sealed class LeadService(IDbContextFactory<SiteDbContext> dbFactory, TimeProvider clock, ILogger<LeadService> logger)
{
    public static string? Validate(LeadInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 200) return "Укажите имя.";
        if (Phones.Normalize(input.Phone) is null) return "Укажите телефон, например +7 900 000-00-00.";
        if (input.Email.Length > 200 || input.Message.Length > 2000) return "Слишком длинный текст.";
        return null;
    }

    public async Task<int> AddAsync(LeadInput input)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var lead = new Lead
        {
            CreatedAt = clock.GetUtcNow().UtcDateTime, Name = input.Name.Trim(), Phone = Phones.Normalize(input.Phone)!,
            Email = input.Email.Trim(), Message = input.Message.Trim(),
            SourcePage = input.SourcePage.Length > 200 ? input.SourcePage[..200] : input.SourcePage, Status = LeadStatus.New,
        };
        db.Leads.Add(lead);
        await db.SaveChangesAsync();
        // Персональные данные в журнал не пишем — только номер заявки.
        logger.LogInformation("Новая заявка №{Id} со страницы {Page}", lead.Id, lead.SourcePage);
        return lead.Id;
    }

    public async Task<List<Lead>> ListAsync(LeadStatus? status, int take = 200)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var q = db.Leads.AsNoTracking();
        if (status is not null) q = q.Where(l => l.Status == status);
        return await q.OrderByDescending(l => l.CreatedAt).Take(take).ToListAsync();
    }

    public async Task<int> CountNewAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Leads.CountAsync(l => l.Status == LeadStatus.New);
    }

    public async Task UpdateAsync(int id, LeadStatus status, string note)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.Leads.Where(l => l.Id == id).ExecuteUpdateAsync(s => s
            .SetProperty(l => l.Status, status)
            .SetProperty(l => l.Note, note.Length > 1000 ? note[..1000] : note));
    }

    public async Task DeleteAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.Leads.Where(l => l.Id == id).ExecuteDeleteAsync();
    }
}
