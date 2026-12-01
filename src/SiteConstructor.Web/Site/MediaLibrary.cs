using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SiteConstructor.Web.Data;

namespace SiteConstructor.Web.Site;

public sealed record MediaInfo(string ContentType, int? Width, int? Height);
public sealed record MediaRow(int Id, string FileName, string ContentType, long Size, int? Width, int? Height, string Alt, DateTime CreatedAt);

/// <summary>
/// Медиатека: картинки в БД (bytea), отдаются по /media/{id}. Тип определяется по содержимому (JPEG, PNG, WebP, GIF),
/// SVG не принимается (в нём может быть скрипт). Лимит — 8 МБ. Отдача кэшируется в памяти и в браузере (новая картинка — новый id).
/// </summary>
public sealed class MediaLibrary(IDbContextFactory<SiteDbContext> dbFactory, TimeProvider clock)
{
    public const long MaxBytes = 8 * 1024 * 1024;
    private const long MemoryCacheLimit = 256L * 1024 * 1024;

    private readonly ConcurrentDictionary<int, (string ContentType, byte[] Bytes)> _memory = new();
    private long _memoryBytes;

    public static string HashOf(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Тип и размеры картинки по первым байтам. null — не картинка или неподдерживаемый формат.</summary>
    public static MediaInfo? Inspect(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 24 && b[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
            return new("image/png", BinaryPrimitives.ReadInt32BigEndian(b[16..]), BinaryPrimitives.ReadInt32BigEndian(b[20..]));
        if (b.Length >= 10 && b[0] == 'G' && b[1] == 'I' && b[2] == 'F')
            return new("image/gif", BinaryPrimitives.ReadUInt16LittleEndian(b[6..]), BinaryPrimitives.ReadUInt16LittleEndian(b[8..]));
        if (b.Length >= 30 && b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8))
        {
            var chunk = b[12..16];
            if (chunk.SequenceEqual("VP8X"u8))
                return new("image/webp", 1 + (b[24] | b[25] << 8 | b[26] << 16), 1 + (b[27] | b[28] << 8 | b[29] << 16));
            if (chunk.SequenceEqual("VP8 "u8))
                return new("image/webp", BinaryPrimitives.ReadUInt16LittleEndian(b[26..]) & 0x3FFF, BinaryPrimitives.ReadUInt16LittleEndian(b[28..]) & 0x3FFF);
            if (chunk.SequenceEqual("VP8L"u8))
            {
                var bits = BinaryPrimitives.ReadUInt32LittleEndian(b[21..]);
                return new("image/webp", (int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
            }
            return new("image/webp", null, null);
        }
        if (b.Length >= 4 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF)
        {
            // Ищем маркер SOF (размеры кадра).
            var i = 2;
            while (i + 9 < b.Length)
            {
                if (b[i] != 0xFF) { i++; continue; }
                var marker = b[i + 1];
                if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                    return new("image/jpeg", BinaryPrimitives.ReadUInt16BigEndian(b[(i + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(b[(i + 5)..]));
                if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7)) { i += 2; continue; }
                i += 2 + BinaryPrimitives.ReadUInt16BigEndian(b[(i + 2)..]);
            }
            return new("image/jpeg", null, null);
        }
        return null;
    }

    public async Task<List<MediaRow>> ListAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.MediaFiles.AsNoTracking().OrderByDescending(m => m.CreatedAt)
            .Select(m => new MediaRow(m.Id, m.FileName, m.ContentType, m.Size, m.Width, m.Height, m.Alt, m.CreatedAt)).ToListAsync();
    }

    /// <summary>Сохранить картинку. Возвращает id (существующий, если такой файл уже есть) или текст ошибки.</summary>
    public async Task<(int? Id, string? Error)> SaveAsync(string fileName, byte[] bytes, string alt = "")
    {
        if (bytes.Length == 0) return (null, "Файл пустой.");
        if (bytes.Length > MaxBytes) return (null, $"Файл больше {MaxBytes / 1024 / 1024} МБ. Уменьшите картинку.");
        var info = Inspect(bytes);
        if (info is null) return (null, "Это не картинка JPEG, PNG, WebP или GIF.");
        var hash = HashOf(bytes);
        await using var db = await dbFactory.CreateDbContextAsync();
        var existing = await db.MediaFiles.Where(m => m.Hash == hash).Select(m => (int?)m.Id).FirstOrDefaultAsync();
        if (existing is not null) return (existing, null);
        var name = Path.GetFileName(fileName);
        var file = new MediaFile
        {
            FileName = name.Length > 200 ? name[..200] : name, ContentType = info.ContentType, Size = bytes.Length,
            Width = info.Width, Height = info.Height, Alt = alt, Hash = hash, Content = bytes, CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.MediaFiles.Add(file);
        await db.SaveChangesAsync();
        return (file.Id, null);
    }

    public async Task UpdateAltAsync(int id, string alt)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.MediaFiles.Where(m => m.Id == id).ExecuteUpdateAsync(s => s.SetProperty(m => m.Alt, alt.Length > 300 ? alt[..300] : alt));
    }

    /// <summary>Где используется картинка: страницы (черновики и опубликованные), статьи, настройки.</summary>
    public async Task<List<string>> UsagesAsync(int id)
    {
        var needle = $"/media/{id}";
        await using var db = await dbFactory.CreateDbContextAsync();
        var result = new List<string>();
        var pages = await db.Blocks.Where(b => b.PageVersion.Status != PageVersionStatus.Archived && b.Data.Contains(needle))
            .Select(b => b.PageVersion.Page.Title + (b.PageVersion.Status == PageVersionStatus.Draft ? " (черновик)" : "")).Distinct().ToListAsync();
        result.AddRange(pages.Select(p => "Страница «" + p + "»"));
        result.AddRange(await db.Articles.Where(a => a.CoverImage.Contains(needle) || a.Body.Contains(needle)).Select(a => "Статья «" + a.Title + "»").ToListAsync());
        if (await db.Settings.AnyAsync(s => s.SettingsJson.Contains(needle) || s.ThemeJson.Contains(needle)))
            result.Add("Настройки сайта");
        return result;
    }

    public async Task DeleteAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.MediaFiles.Where(m => m.Id == id).ExecuteDeleteAsync();
        if (_memory.TryRemove(id, out var old)) Interlocked.Add(ref _memoryBytes, -old.Bytes.Length);
    }

    public async Task<(string ContentType, byte[] Bytes)?> GetAsync(int id)
    {
        if (_memory.TryGetValue(id, out var hit)) return hit;
        await using var db = await dbFactory.CreateDbContextAsync();
        var file = await db.MediaFiles.AsNoTracking().Where(m => m.Id == id).Select(m => new { m.ContentType, m.Content }).FirstOrDefaultAsync();
        if (file is null) return null;
        var entry = (file.ContentType, file.Content);
        if (Interlocked.Read(ref _memoryBytes) + file.Content.Length <= MemoryCacheLimit && _memory.TryAdd(id, entry))
            Interlocked.Add(ref _memoryBytes, file.Content.Length);
        return entry;
    }
}

/// <summary>Медиатека для форм редактора: картинки из БД и встроенные из wwwroot/img.</summary>
public sealed class ServerMediaCatalog(MediaLibrary media, IWebHostEnvironment env) : IMediaCatalog
{
    public long MaxBytes => MediaLibrary.MaxBytes;

    public async Task<List<MediaItem>> ListAsync() =>
        (await media.ListAsync()).Select(m => new MediaItem($"/media/{m.Id}", m.FileName, m.Alt)).ToList();

    public async Task<(string? Url, string? Error)> UploadAsync(string fileName, byte[] bytes)
    {
        var (id, error) = await media.SaveAsync(fileName, bytes);
        return (id is null ? null : $"/media/{id}", error);
    }

    public IReadOnlyList<string> BuiltInImages()
    {
        var dir = Path.Combine(env.WebRootPath, "img");
        return Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories)
                .Where(f => f.EndsWith(".svg") || f.EndsWith(".png") || f.EndsWith(".jpg") || f.EndsWith(".webp"))
                .Select(f => "/img/" + Path.GetRelativePath(dir, f).Replace('\\', '/')).OrderBy(x => x).ToList()
            : [];
    }
}

public static class MediaEndpoints
{
    public static void MapMediaEndpoints(this WebApplication app)
    {
        // /media/12 и /media/12/имя.jpg (имя — только для красивых адресов и статического экспорта).
        app.MapGet("/media/{id:int}/{name?}", async (int id, MediaLibrary media, HttpContext ctx) =>
        {
            var file = await media.GetAsync(id);
            if (file is null) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            ctx.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.Bytes(file.Value.Bytes, file.Value.ContentType);
        });
    }
}
