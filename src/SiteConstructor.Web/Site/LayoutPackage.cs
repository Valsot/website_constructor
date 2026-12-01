using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SiteConstructor.Web.Blocks;

namespace SiteConstructor.Web.Site;

/// <summary>
/// Пакет вёрстки — весь сайт в одном JSON: тема, настройки, страницы с блоками, статьи и картинки (base64).
/// Используется для встроенных вёрсток, сохранения «как вёрстку», скачивания/загрузки файлом и восстановления сайта.
/// Формат версионирован (<see cref="Format"/>), чтобы будущие версии программы могли читать старые файлы.
/// </summary>
public sealed class LayoutPackage
{
    public const string CurrentFormat = "site-constructor/layout@1";

    public string Format { get; set; } = CurrentFormat;
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public JsonObject Theme { get; set; } = [];
    public JsonObject Settings { get; set; } = [];
    public List<PackagePage> Pages { get; set; } = [];
    /// <summary>Статьи. null — пакет статей не содержит, при применении статьи сайта не трогаются.</summary>
    public List<PackageArticle>? Articles { get; set; }
    public List<PackageMedia> Media { get; set; } = [];

    public static LayoutPackage Parse(string json)
    {
        var p = JsonSerializer.Deserialize<LayoutPackage>(json, BlockTypes.Json)
                ?? throw new InvalidDataException("Пустой файл вёрстки.");
        if (p.Format != CurrentFormat)
            throw new InvalidDataException($"Неизвестный формат вёрстки «{p.Format}». Ожидается {CurrentFormat}.");
        foreach (var page in p.Pages)
        {
            if (page.Path.Length == 0 || page.Path[0] != '/')
                throw new InvalidDataException($"Неверный адрес страницы «{page.Path}».");
        }
        return p;
    }

    public string ToJson(bool indented = true) =>
        JsonSerializer.Serialize(this, new JsonSerializerOptions(BlockTypes.Json) { WriteIndented = indented });

    public ThemeSettings ThemeSettings() => Theme.Deserialize<ThemeSettings>(BlockTypes.Json) ?? new();
    public SiteSettings SiteSettings() => Settings.Deserialize<SiteSettings>(BlockTypes.Json) ?? new();
}

public sealed class PackagePage
{
    public string Path { get; set; } = "/";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public bool IsPublished { get; set; } = true;
    public JsonObject Options { get; set; } = [];
    public List<PackageBlock> Blocks { get; set; } = [];
}

public sealed class PackageBlock
{
    public string Type { get; set; } = "";
    public bool IsVisible { get; set; } = true;
    public string Style { get; set; } = "";
    public string Anchor { get; set; } = "";
    public JsonObject Data { get; set; } = [];

    public static PackageBlock From(object settings, string anchor = "", string style = "") => new()
    {
        Type = BlockTypes.KeyOf(settings.GetType()),
        Anchor = anchor,
        Style = style,
        Data = JsonSerializer.SerializeToNode(settings, settings.GetType(), BlockTypes.Json)!.AsObject(),
    };
}

public sealed class PackageArticle
{
    public string Slug { get; set; } = "";
    public string Title { get; set; } = "";
    public string Excerpt { get; set; } = "";
    public string Lead { get; set; } = "";
    public string Body { get; set; } = "";
    public string CoverImage { get; set; } = "";
    public DateOnly PublishedOn { get; set; }
    public int ReadMinutes { get; set; } = 5;
    public bool IsPublished { get; set; } = true;
    public string SeoDescription { get; set; } = "";
}

/// <summary>Картинка медиатеки внутри пакета: прежний id (на него ссылаются блоки как /media/{id}) и содержимое.</summary>
public sealed class PackageMedia
{
    public int Id { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public string Alt { get; set; } = "";
    public string Base64 { get; set; } = "";
}

public static partial class MediaRefs
{
    [GeneratedRegex(@"/media/(\d+)(?=[""/?#\s]|$)")]
    public static partial Regex Pattern();

    public static IEnumerable<int> Find(string text) =>
        Pattern().Matches(text).Select(m => int.Parse(m.Groups[1].Value)).Distinct();

    /// <summary>Заменяет ссылки /media/{старый id} на новые id.</summary>
    public static string Remap(string text, IReadOnlyDictionary<int, int> map) =>
        Pattern().Replace(text, m => map.TryGetValue(int.Parse(m.Groups[1].Value), out var id) ? $"/media/{id}" : m.Value);
}
