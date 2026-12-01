using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.JSInterop;
using SiteConstructor.Web.Blocks;
using SiteConstructor.Web.Site;

namespace SiteConstructor.Demo;

public sealed record SavedDemoLayout(string Name, string Description, DateTime CreatedAt, string Json);

public sealed record DemoImage(string Name, string Url);

/// <summary>Что делать со страницами при применении вёрстки (как в настоящей админке).</summary>
public enum DemoApplyMode { ThemeOnly, ThemeAndPages, Everything }

/// <summary>
/// Весь демо-сайт — один пакет вёрстки (<see cref="LayoutPackage"/>) в localStorage браузера.
/// Админка правит его, предпросмотр в iframe перечитывает при событии storage (то же хранилище, тот же адрес сайта).
/// </summary>
public sealed class DemoState(IJSRuntime js)
{
    private const string SiteKey = "site-constructor-demo:site";
    private const string LayoutsKey = "site-constructor-demo:layouts";
    private const string ImagesKey = "site-constructor-demo:images";

    public LayoutPackage Package { get; private set; } = BuiltInLayouts.Get(BuiltInLayouts.DefaultKey)!.Build();
    public List<SavedDemoLayout> Layouts { get; private set; } = [];
    public List<DemoImage> Images { get; private set; } = [];
    public string? StorageError { get; private set; }

    public event Action? Changed;

    public async Task LoadAsync()
    {
        try
        {
            var json = await js.InvokeAsync<string?>("scDemo.load", SiteKey);
            if (!string.IsNullOrEmpty(json)) Package = LayoutPackage.Parse(json);
            var layouts = await js.InvokeAsync<string?>("scDemo.load", LayoutsKey);
            Layouts = string.IsNullOrEmpty(layouts) ? [] : JsonSerializer.Deserialize<List<SavedDemoLayout>>(layouts, BlockTypes.Json) ?? [];
            var images = await js.InvokeAsync<string?>("scDemo.load", ImagesKey);
            Images = string.IsNullOrEmpty(images) ? [] : JsonSerializer.Deserialize<List<DemoImage>>(images, BlockTypes.Json) ?? [];
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            // Испорченные данные в браузере — начинаем с исходной вёрстки.
            Package = BuiltInLayouts.Get(BuiltInLayouts.DefaultKey)!.Build();
        }
        Changed?.Invoke();
    }

    public async Task SaveAsync()
    {
        StorageError = await js.InvokeAsync<string?>("scDemo.save", SiteKey, Package.ToJson(false));
        Changed?.Invoke();
    }

    private async Task SaveListsAsync()
    {
        StorageError = await js.InvokeAsync<string?>("scDemo.save", LayoutsKey, JsonSerializer.Serialize(Layouts, BlockTypes.Json))
                       ?? await js.InvokeAsync<string?>("scDemo.save", ImagesKey, JsonSerializer.Serialize(Images, BlockTypes.Json));
    }

    public SiteLook Look() => SiteLook.Of(
        Package.Settings.Deserialize<SiteSettings>(BlockTypes.Json) ?? new(),
        Package.Theme.Deserialize<ThemeSettings>(BlockTypes.Json) ?? new());

    public List<ArticleView> Articles(bool onlyPublished = true) => (Package.Articles ?? [])
        .Select((a, i) => (a, i))
        .Where(x => !onlyPublished || x.a.IsPublished)
        .OrderByDescending(x => x.a.PublishedOn)
        .Select(x => new ArticleView(x.i, x.a.Slug, x.a.Title, x.a.Excerpt, x.a.Lead, x.a.Body, x.a.CoverImage, x.a.PublishedOn, x.a.ReadMinutes, x.a.SeoDescription))
        .ToList();

    public PackagePage? Page(string path) => Package.Pages.FirstOrDefault(p => p.Path == path);

    public ThemeSettings Theme() => Package.Theme.Deserialize<ThemeSettings>(BlockTypes.Json) ?? new();
    public SiteSettings Settings() => Package.Settings.Deserialize<SiteSettings>(BlockTypes.Json) ?? new();

    public Task SetThemeAsync(ThemeSettings theme)
    {
        Package.Theme = JsonSerializer.SerializeToNode(theme, BlockTypes.Json)!.AsObject();
        return SaveAsync();
    }

    public Task SetSettingsAsync(SiteSettings settings)
    {
        Package.Settings = JsonSerializer.SerializeToNode(settings, BlockTypes.Json)!.AsObject();
        return SaveAsync();
    }

    public static JsonObject ToNode(object settings) =>
        JsonSerializer.SerializeToNode(settings, settings.GetType(), BlockTypes.Json)!.AsObject();

    /// <summary>Применить вёрстку к демо-сайту. Перед этим текущий сайт сохраняется в список вёрсток («До применения…»).</summary>
    public async Task ApplyAsync(LayoutPackage source, DemoApplyMode mode)
    {
        await SaveLayoutAsync($"До применения «{source.Name}»", "Сохранено автоматически", auto: true);
        var copy = LayoutPackage.Parse(source.ToJson(false));
        Package.Theme = copy.Theme;
        if (mode == DemoApplyMode.Everything)
        {
            Package.Settings = copy.Settings;
            if (copy.Articles is not null) Package.Articles = copy.Articles;
        }
        if (mode != DemoApplyMode.ThemeOnly)
        {
            foreach (var page in copy.Pages)
            {
                var index = Package.Pages.FindIndex(p => p.Path == page.Path);
                if (index >= 0) Package.Pages[index] = page;
                else Package.Pages.Add(page);
            }
        }
        Package.Name = source.Name;
        await SaveAsync();
    }

    public async Task ResetAsync()
    {
        Package = BuiltInLayouts.Get(BuiltInLayouts.DefaultKey)!.Build();
        Layouts = [];
        Images = [];
        await SaveListsAsync();
        await SaveAsync();
    }

    public async Task SaveLayoutAsync(string name, string description, bool auto = false)
    {
        Layouts.Insert(0, new SavedDemoLayout(name, description, DateTime.UtcNow, Package.ToJson(false)));
        // Автосохранений держим не больше 5, чтобы не переполнить хранилище браузера.
        var autos = Layouts.Where(l => l.Description == "Сохранено автоматически").Skip(5).ToList();
        foreach (var a in autos) Layouts.Remove(a);
        await SaveListsAsync();
    }

    public async Task AddLayoutAsync(SavedDemoLayout layout)
    {
        Layouts.Insert(0, layout);
        await SaveListsAsync();
        Changed?.Invoke();
    }

    public async Task DeleteLayoutAsync(SavedDemoLayout layout)
    {
        Layouts.Remove(layout);
        await SaveListsAsync();
    }

    public async Task<string?> AddImageAsync(string name, string dataUrl)
    {
        Images.Insert(0, new DemoImage(name, dataUrl));
        await SaveListsAsync();
        if (StorageError is not null)
        {
            Images.RemoveAt(0);
            await SaveListsAsync();
            return "Не хватает места в хранилище браузера. В демо картинки хранятся в браузере — возьмите файл поменьше.";
        }
        return null;
    }
}

/// <summary>Данные сайта для компонентов (шапка, подвал, блок «Статьи») — из демо-хранилища.</summary>
public sealed class DemoSiteData(DemoState state) : ISiteData
{
    public Task<SiteLook> GetLookAsync() => Task.FromResult(state.Look());
    public Task<List<ArticleView>> ArticlesAsync() => Task.FromResult(state.Articles());
}

/// <summary>Картинки в демо: встроенные и загруженные в браузер (data:-адреса в localStorage).</summary>
public sealed class DemoMediaCatalog(DemoState state) : IMediaCatalog
{
    public long MaxBytes => 600 * 1024;

    public Task<List<MediaItem>> ListAsync() =>
        Task.FromResult(state.Images.Select(i => new MediaItem(i.Url, i.Name, "")).ToList());

    public async Task<(string? Url, string? Error)> UploadAsync(string fileName, byte[] bytes)
    {
        string? type = bytes switch
        {
            [0x89, 0x50, 0x4E, 0x47, ..] => "image/png",
            [0xFF, 0xD8, 0xFF, ..] => "image/jpeg",
            [(byte)'G', (byte)'I', (byte)'F', ..] => "image/gif",
            [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..] => "image/webp",
            _ => null,
        };
        if (type is null) return (null, "Это не картинка JPEG, PNG, WebP или GIF.");
        var url = $"data:{type};base64,{Convert.ToBase64String(bytes)}";
        var error = await state.AddImageAsync(fileName, url);
        return error is null ? (url, null) : (null, error);
    }

    public IReadOnlyList<string> BuiltInImages() => SiteInfo.DemoImages;
}
