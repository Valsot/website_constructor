using System.Text.Json;
using System.Text.RegularExpressions;
using SiteConstructor.Web.Blocks;

namespace SiteConstructor.Web.Site;

public sealed record RenderBlock(int Id, BlockType Type, object Settings, string Style, string Anchor, bool IsVisible);

public sealed record RenderPage(int PageId, int VersionId, string Path, string Title, string Description, PageOptions Options, IReadOnlyList<RenderBlock> Blocks)
{
    /// <summary>Страница из пакета вёрстки (демо-админка в браузере). Id блока — его номер на странице.</summary>
    public static RenderPage FromPackage(PackagePage page, bool onlyVisible = true)
    {
        var blocks = new List<RenderBlock>();
        for (var i = 0; i < page.Blocks.Count; i++)
        {
            var b = page.Blocks[i];
            if ((onlyVisible && !b.IsVisible) || BlockTypes.Find(b.Type) is not { } type) continue;
            blocks.Add(new RenderBlock(i, type, type.Deserialize(b.Data.ToJsonString()), b.Style, b.Anchor, b.IsVisible));
        }
        var options = page.Options.Deserialize<PageOptions>(BlockTypes.Json) ?? new PageOptions();
        return new RenderPage(0, 0, page.Path, page.Title, page.Description, options, blocks);
    }
}

public sealed record SiteLook(SiteSettings Settings, ThemeSettings Theme, string ThemeCss)
{
    public static SiteLook Of(SiteSettings settings, ThemeSettings theme) => new(settings, theme, Site.Theme.ToCss(theme));
}

public sealed record ArticleView(int Id, string Slug, string Title, string Excerpt, string Lead, string Body, string CoverImage,
    DateOnly PublishedOn, int ReadMinutes, string SeoDescription);

/// <summary>Откуда компоненты сайта берут общие данные: на сервере — из БД (SiteStore), в демо — из браузера.</summary>
public interface ISiteData
{
    Task<SiteLook> GetLookAsync();
    Task<List<ArticleView>> ArticlesAsync();
}

public sealed record MediaItem(string Url, string Name, string Alt);

/// <summary>Картинки для выбора в редакторе: на сервере — медиатека в БД, в демо — картинки в браузере.</summary>
public interface IMediaCatalog
{
    long MaxBytes { get; }
    Task<List<MediaItem>> ListAsync();
    /// <summary>Сохранить картинку. Возвращает адрес для блока или текст ошибки.</summary>
    Task<(string? Url, string? Error)> UploadAsync(string fileName, byte[] bytes);
    IReadOnlyList<string> BuiltInImages();
}

/// <summary>Общие параметры отрисовки.</summary>
public static class SiteInfo
{
    public static string Version { get; set; } = typeof(SiteInfo).Assembly.GetName().Version?.ToString(3) ?? "1";

    /// <summary>Префикс адресов файлов сайта (/css, /img). На сервере пусто; в демо на GitHub Pages — путь приложения.</summary>
    public static string AssetPrefix { get; set; } = "";

    public static string Asset(string url) =>
        AssetPrefix.Length > 0 && url.StartsWith('/') && !url.StartsWith("//") ? AssetPrefix.TrimEnd('/') + url : url;

    /// <summary>Встроенные картинки (wwwroot/img/demo) — список для выбора в демо, где нет файловой системы.</summary>
    public static readonly IReadOnlyList<string> DemoImages =
    [
        "/img/demo/hero.svg", "/img/demo/logo.svg", "/img/demo/person-1.svg", "/img/demo/person-2.svg",
        "/img/demo/article-1.svg", "/img/demo/article-2.svg", "/img/demo/article-3.svg",
    ];
}

public static partial class Anchors
{
    [GeneratedRegex("[^a-z0-9-]")]
    private static partial Regex Junk();

    /// <summary>Якорь блока: латиница, цифры, дефис, до 50 символов.</summary>
    public static string Normalize(string? anchor)
    {
        var a = Junk().Replace((anchor ?? "").Trim().TrimStart('#').ToLowerInvariant(), "");
        return a.Length > 50 ? a[..50] : a;
    }
}
