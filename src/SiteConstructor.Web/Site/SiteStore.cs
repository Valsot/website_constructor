using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SiteConstructor.Web.Blocks;
using SiteConstructor.Web.Data;

namespace SiteConstructor.Web.Site;

public sealed record RenderBlock(int Id, BlockType Type, object Settings, string Style, string Anchor, bool IsVisible);

public sealed record RenderPage(int PageId, int VersionId, string Path, string Title, string Description, PageOptions Options, IReadOnlyList<RenderBlock> Blocks);

public sealed record SiteLook(SiteSettings Settings, ThemeSettings Theme, string ThemeCss);

public sealed record ArticleView(int Id, string Slug, string Title, string Excerpt, string Lead, string Body, string CoverImage,
    DateOnly PublishedOn, int ReadMinutes, string SeoDescription);

/// <summary>Чтение опубликованного содержимого для сайта (с кэшем).</summary>
public sealed class SiteStore(IDbContextFactory<SiteDbContext> dbFactory, SiteCache cache)
{
    public Task<SiteLook> GetLookAsync() => cache.GetAsync("look", async () =>
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync();
        var settings = ReadJson<SiteSettings>(row?.SettingsJson);
        var theme = ReadJson<ThemeSettings>(row?.ThemeJson);
        return new SiteLook(settings, theme, Theme.ToCss(theme));
    });

    public static T ReadJson<T>(string? json) where T : new()
    {
        if (string.IsNullOrWhiteSpace(json)) return new T();
        try { return JsonSerializer.Deserialize<T>(json, BlockTypes.Json) ?? new T(); }
        catch (JsonException) { return new T(); }
    }

    public Task<RenderPage?> GetPublishedAsync(string path) => cache.GetAsync("page:" + path, async () =>
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var version = await db.PageVersions.AsNoTracking()
            .Where(v => v.Page.Path == path && v.Page.IsPublished && v.Status == PageVersionStatus.Published)
            .Include(v => v.Page).Include(v => v.Blocks)
            .FirstOrDefaultAsync();
        return version is null ? null : ToRender(version, onlyVisible: true);
    });

    /// <summary>Любая версия страницы — для предпросмотра черновика и старых версий в админке. Без кэша.</summary>
    public async Task<RenderPage?> GetVersionAsync(int versionId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var version = await db.PageVersions.AsNoTracking().Where(v => v.Id == versionId)
            .Include(v => v.Page).Include(v => v.Blocks).FirstOrDefaultAsync();
        return version is null ? null : ToRender(version, onlyVisible: true);
    }

    public static RenderPage ToRender(PageVersion version, bool onlyVisible)
    {
        var blocks = version.Blocks
            .Where(b => !onlyVisible || b.IsVisible)
            .OrderBy(b => b.SortOrder)
            .Select(b => BlockTypes.Find(b.Type) is { } type ? new RenderBlock(b.Id, type, type.Deserialize(b.Data), b.Style, b.Anchor, b.IsVisible) : null)
            .OfType<RenderBlock>()
            .ToList();
        var p = version.Page;
        return new RenderPage(p.Id, version.Id, p.Path, p.Title, p.Description, ReadJson<PageOptions>(p.OptionsJson), blocks);
    }

    public Task<List<string>> PublishedPathsAsync() => cache.GetAsync("paths", async () =>
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Pages.AsNoTracking()
            .Where(p => p.IsPublished && p.Versions.Any(v => v.Status == PageVersionStatus.Published))
            .OrderBy(p => p.SortOrder).Select(p => p.Path).ToListAsync();
    });

    public Task<List<ArticleView>> ArticlesAsync() => cache.GetAsync("articles", async () =>
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Articles.AsNoTracking().Where(a => a.IsPublished)
            .OrderByDescending(a => a.PublishedOn).ThenByDescending(a => a.Id)
            .Select(a => new ArticleView(a.Id, a.Slug, a.Title, a.Excerpt, a.Lead, "", a.CoverImage, a.PublishedOn, a.ReadMinutes, a.SeoDescription))
            .ToListAsync();
    });

    public Task<ArticleView?> ArticleAsync(string slug) => cache.GetAsync("article:" + slug, async () =>
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Articles.AsNoTracking().Where(a => a.Slug == slug && a.IsPublished)
            .Select(a => new ArticleView(a.Id, a.Slug, a.Title, a.Excerpt, a.Lead, a.Body, a.CoverImage, a.PublishedOn, a.ReadMinutes, a.SeoDescription))
            .FirstOrDefaultAsync();
    });

    /// <summary>Статья по id без проверки публикации — предпросмотр в админке.</summary>
    public async Task<ArticleView?> ArticleForPreviewAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Articles.AsNoTracking().Where(a => a.Id == id)
            .Select(a => new ArticleView(a.Id, a.Slug, a.Title, a.Excerpt, a.Lead, a.Body, a.CoverImage, a.PublishedOn, a.ReadMinutes, a.SeoDescription))
            .FirstOrDefaultAsync();
    }
}
