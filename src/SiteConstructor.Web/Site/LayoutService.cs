using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SiteConstructor.Web.Blocks;
using SiteConstructor.Web.Data;

namespace SiteConstructor.Web.Site;

public sealed record LayoutRow(int? Id, string Key, string Name, string Description, LayoutKind? Kind, DateTime? CreatedAt, string? CreatedBy, bool IsBuiltIn);

/// <summary>Что делать со страницами сайта при применении вёрстки.</summary>
public enum ApplyMode
{
    /// <summary>Только тема (цвета, шрифты, скругления). Страницы и настройки не меняются.</summary>
    ThemeOnly,
    /// <summary>Тема и все страницы из вёрстки (новые опубликованные версии; старые остаются в истории). Страницы сайта, которых нет в вёрстке, не трогаются.</summary>
    ThemeAndPages,
    /// <summary>Всё: тема, настройки (контакты, меню), страницы и статьи из вёрстки.</summary>
    Everything,
}

/// <summary>
/// Вёрстки: снимок сайта (<see cref="LayoutPackage"/>), сохранение, применение, файлы.
/// Перед применением автоматически сохраняется резервная вёрстка «до применения» — к ней можно вернуться.
/// </summary>
public sealed class LayoutService(IDbContextFactory<SiteDbContext> dbFactory, SiteCache cache, TimeProvider clock, ILogger<LayoutService> logger)
{
    public const int MaxAutoBackups = 10;

    public async Task<List<LayoutRow>> ListAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var saved = await db.Layouts.OrderByDescending(l => l.CreatedAt)
            .Select(l => new LayoutRow(l.Id, "saved:" + l.Id, l.Name, l.Description, l.Kind, l.CreatedAt, l.CreatedBy, false))
            .ToListAsync();
        var builtIn = BuiltInLayouts.All.Select(b => new LayoutRow(null, "builtin:" + b.Key, b.Name, b.Description, null, null, null, true));
        return builtIn.Concat(saved).ToList();
    }

    public async Task<LayoutPackage> LoadAsync(string key)
    {
        if (key.StartsWith("builtin:"))
            return BuiltInLayouts.Get(key["builtin:".Length..])?.Build() ?? throw new KeyNotFoundException("Встроенная вёрстка не найдена.");
        var id = int.Parse(key["saved:".Length..]);
        await using var db = await dbFactory.CreateDbContextAsync();
        var row = await db.Layouts.FindAsync(id) ?? throw new KeyNotFoundException("Вёрстка не найдена.");
        return LayoutPackage.Parse(row.PackageJson);
    }

    /// <summary>Снимок текущего сайта: опубликованные версии страниц (или черновики, если <paramref name="useDrafts"/>).</summary>
    public async Task<LayoutPackage> ExportAsync(string name, string description, bool includeArticles = true, bool useDrafts = false)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var settingsRow = await db.Settings.AsNoTracking().FirstOrDefaultAsync();
        var package = new LayoutPackage
        {
            Name = name,
            Description = description,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
            Theme = JsonNode.Parse(settingsRow?.ThemeJson ?? "{}")?.AsObject() ?? [],
            Settings = JsonNode.Parse(settingsRow?.SettingsJson ?? "{}")?.AsObject() ?? [],
        };

        var pages = await db.Pages.AsNoTracking().OrderBy(p => p.SortOrder).ThenBy(p => p.Path).ToListAsync();
        foreach (var page in pages)
        {
            var versions = db.PageVersions.AsNoTracking().Where(v => v.PageId == page.Id);
            var version = useDrafts
                ? await versions.Where(v => v.Status == PageVersionStatus.Draft).Include(v => v.Blocks).FirstOrDefaultAsync()
                : null;
            version ??= await versions.Where(v => v.Status == PageVersionStatus.Published).Include(v => v.Blocks).FirstOrDefaultAsync();
            if (version is null) continue;
            package.Pages.Add(new PackagePage
            {
                Path = page.Path,
                Title = page.Title,
                Description = page.Description,
                IsPublished = page.IsPublished,
                Options = JsonNode.Parse(page.OptionsJson)?.AsObject() ?? [],
                Blocks = version.Blocks.OrderBy(b => b.SortOrder).Select(b => new PackageBlock
                {
                    Type = b.Type, IsVisible = b.IsVisible, Style = b.Style, Anchor = b.Anchor,
                    Data = JsonNode.Parse(b.Data)?.AsObject() ?? [],
                }).ToList(),
            });
        }

        if (includeArticles)
        {
            package.Articles = await db.Articles.AsNoTracking().OrderByDescending(a => a.PublishedOn)
                .Select(a => new PackageArticle
                {
                    Slug = a.Slug, Title = a.Title, Excerpt = a.Excerpt, Lead = a.Lead, Body = a.Body, CoverImage = a.CoverImage,
                    PublishedOn = a.PublishedOn, ReadMinutes = a.ReadMinutes, IsPublished = a.IsPublished, SeoDescription = a.SeoDescription,
                }).ToListAsync();
        }

        // Картинки медиатеки, на которые ссылается пакет, — внутрь пакета, чтобы файл был самодостаточным.
        var ids = MediaRefs.Find(package.ToJson(false)).ToList();
        if (ids.Count > 0)
        {
            package.Media = await db.MediaFiles.AsNoTracking().Where(m => ids.Contains(m.Id))
                .Select(m => new PackageMedia { Id = m.Id, FileName = m.FileName, ContentType = m.ContentType, Alt = m.Alt, Base64 = Convert.ToBase64String(m.Content) })
                .ToListAsync();
        }
        return package;
    }

    public async Task<int> SaveAsync(LayoutPackage package, LayoutKind kind, string? by)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var row = new SavedLayout
        {
            Name = Trim(package.Name, 150), Description = Trim(package.Description, 500), Kind = kind,
            CreatedAt = clock.GetUtcNow().UtcDateTime, CreatedBy = by, PackageJson = package.ToJson(false),
        };
        db.Layouts.Add(row);
        await db.SaveChangesAsync();
        if (kind == LayoutKind.AutoBackup)
        {
            var old = await db.Layouts.Where(l => l.Kind == LayoutKind.AutoBackup).OrderByDescending(l => l.CreatedAt).Skip(MaxAutoBackups).ToListAsync();
            db.Layouts.RemoveRange(old);
            await db.SaveChangesAsync();
        }
        return row.Id;
    }

    public async Task RenameAsync(int id, string name, string description)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var row = await db.Layouts.FindAsync(id) ?? throw new KeyNotFoundException();
        row.Name = Trim(name, 150);
        row.Description = Trim(description, 500);
        if (row.Kind == LayoutKind.AutoBackup) row.Kind = LayoutKind.Saved;
        await db.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.Layouts.Where(l => l.Id == id).ExecuteDeleteAsync();
    }

    /// <summary>Применить вёрстку. Перед этим текущий сайт сохраняется резервной вёрсткой (кроме первого наполнения пустой базы).</summary>
    public async Task ApplyAsync(LayoutPackage package, ApplyMode mode, string? by, bool backup = true)
    {
        if (backup)
        {
            var snapshot = await ExportAsync($"До применения «{package.Name}»",
                $"Сохранено автоматически {SiteTime.Format(clock.GetUtcNow().UtcDateTime)}" + (by is null ? "" : $", {by}"));
            await SaveAsync(snapshot, LayoutKind.AutoBackup, by);
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var now = clock.GetUtcNow().UtcDateTime;

        // 1. Картинки пакета → медиатека (одинаковые файлы не дублируются), ссылки /media/{id} пересчитываются.
        var map = new Dictionary<int, int>();
        foreach (var m in package.Media)
        {
            var bytes = Convert.FromBase64String(m.Base64);
            var hash = MediaLibrary.HashOf(bytes);
            var existing = await db.MediaFiles.Where(x => x.Hash == hash).Select(x => (int?)x.Id).FirstOrDefaultAsync();
            if (existing is int id)
            {
                map[m.Id] = id;
                continue;
            }
            var info = MediaLibrary.Inspect(bytes) ?? throw new InvalidDataException($"Картинка «{m.FileName}» в вёрстке повреждена или неподдерживаемого типа.");
            var file = new MediaFile
            {
                FileName = Trim(m.FileName, 200), ContentType = info.ContentType, Size = bytes.Length, Width = info.Width, Height = info.Height,
                Alt = Trim(m.Alt, 300), Hash = hash, Content = bytes, CreatedAt = now,
            };
            db.MediaFiles.Add(file);
            await db.SaveChangesAsync();
            map[m.Id] = file.Id;
        }
        string Fix(string json) => map.Count == 0 ? json : MediaRefs.Remap(json, map);

        // 2. Тема и настройки.
        var settings = await db.Settings.FirstOrDefaultAsync();
        if (settings is null)
        {
            settings = new SiteSettingsRow { SettingsJson = "{}", ThemeJson = "{}" };
            db.Settings.Add(settings);
        }
        settings.ThemeJson = Fix(package.Theme.ToJsonString(BlockTypes.Json));
        if (mode == ApplyMode.Everything || settings.SettingsJson == "{}")
            settings.SettingsJson = Fix(package.Settings.ToJsonString(BlockTypes.Json));
        settings.UpdatedAt = now;
        settings.UpdatedBy = by;
        await db.SaveChangesAsync();

        // 3. Страницы: новая опубликованная версия; прежняя опубликованная → архив, черновик удаляется.
        if (mode != ApplyMode.ThemeOnly)
        {
            var order = 0;
            foreach (var pp in package.Pages)
            {
                var page = await db.Pages.FirstOrDefaultAsync(p => p.Path == pp.Path);
                if (page is null)
                {
                    page = new Page { Path = pp.Path, CreatedAt = now };
                    db.Pages.Add(page);
                }
                page.Title = Trim(pp.Title, 200);
                page.Description = Trim(pp.Description, 500);
                page.IsPublished = pp.IsPublished;
                page.SortOrder = order++;
                page.OptionsJson = Fix(pp.Options.ToJsonString(BlockTypes.Json));
                await db.SaveChangesAsync();

                await db.PageVersions.Where(v => v.PageId == page.Id && v.Status == PageVersionStatus.Draft).ExecuteDeleteAsync();
                await db.PageVersions.Where(v => v.PageId == page.Id && v.Status == PageVersionStatus.Published)
                    .ExecuteUpdateAsync(s => s.SetProperty(v => v.Status, PageVersionStatus.Archived));

                var version = new PageVersion
                {
                    PageId = page.Id, Status = PageVersionStatus.Published, CreatedAt = now, PublishedAt = now, PublishedBy = by,
                    Note = $"Вёрстка «{Trim(package.Name, 200)}»",
                };
                var sort = 0;
                foreach (var pb in pp.Blocks)
                {
                    if (BlockTypes.Find(pb.Type) is null)
                    {
                        logger.LogWarning("В вёрстке «{Name}» неизвестный тип блока «{Type}» — пропущен.", package.Name, pb.Type);
                        continue;
                    }
                    version.Blocks.Add(new Block
                    {
                        Type = pb.Type, SortOrder = sort++, IsVisible = pb.IsVisible,
                        Style = BlockTypes.Styles.Any(s => s.Key == pb.Style) ? pb.Style : "",
                        Anchor = PageService.NormalizeAnchor(pb.Anchor),
                        Data = Fix(pb.Data.ToJsonString(BlockTypes.Json)),
                    });
                }
                db.PageVersions.Add(version);
                await db.SaveChangesAsync();
            }
        }

        // 4. Статьи: по адресу (slug) — обновить или добавить. Статьи сайта, которых нет в пакете, остаются.
        if (mode == ApplyMode.Everything && package.Articles is not null)
        {
            foreach (var pa in package.Articles)
            {
                var a = await db.Articles.FirstOrDefaultAsync(x => x.Slug == pa.Slug);
                if (a is null)
                {
                    a = new Article { Slug = Trim(pa.Slug, 150), CreatedAt = now };
                    db.Articles.Add(a);
                }
                a.Title = Trim(pa.Title, 300);
                a.Excerpt = Trim(pa.Excerpt, 1000);
                a.Lead = Trim(pa.Lead, 2000);
                a.Body = pa.Body;
                a.CoverImage = Trim(Fix(pa.CoverImage), 300);
                a.PublishedOn = pa.PublishedOn;
                a.ReadMinutes = Math.Clamp(pa.ReadMinutes, 1, 120);
                a.IsPublished = pa.IsPublished;
                a.SeoDescription = Trim(pa.SeoDescription, 500);
                a.UpdatedAt = now;
            }
            await db.SaveChangesAsync();
        }

        await tx.CommitAsync();
        cache.Invalidate();
        logger.LogInformation("Применена вёрстка «{Name}» ({Mode}), {By}", package.Name, mode, by ?? "система");
    }

    private static string Trim(string? s, int max) => (s ?? "").Length <= max ? s ?? "" : s![..max];
}
