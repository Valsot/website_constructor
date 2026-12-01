using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using SiteConstructor.Web.Admin;
using SiteConstructor.Web.Data;
using SiteConstructor.Web.Site;

namespace SiteConstructor.Web;

public sealed record CliCommand(string Name, string[] Args, string[] RemainingArgs)
{
    public string? Option(string name)
    {
        var i = Array.IndexOf(Args, name);
        return i >= 0 && i + 1 < Args.Length ? Args[i + 1] : null;
    }
}

/// <summary>
/// Команды обслуживания (без запуска сайта):
/// <list type="bullet">
/// <item><c>migrate</c> — создать базу, если её нет, применить миграции, наполнить пустую базу (установщик, обновление);</item>
/// <item><c>reset-password &lt;логин&gt; &lt;пароль&gt;</c> — задать пароль редактора (создаст, если такого нет);</item>
/// <item><c>apply-layout &lt;ключ встроенной вёрстки | путь к .json&gt; [--mode theme|pages|all]</c> — применить вёрстку (с резервной копией);</item>
/// <item><c>backup --out &lt;файл.json&gt;</c> — выгрузить весь сайт файлом вёрстки;</item>
/// <item><c>export --out &lt;папка&gt; [--base-path /repo/] [--variants "Имя=/путь/;…"]</c> — статическая копия сайта (предпросмотр на GitHub Pages).</item>
/// </list>
/// Подключение к базе — как у сайта: ConnectionStrings__Site или config/connection.json.
/// </summary>
public static partial class Cli
{
    private static readonly string[] Known = ["migrate", "reset-password", "apply-layout", "backup", "export"];

    public static CliCommand? Parse(string[] args)
    {
        if (args.Length == 0 || !Known.Contains(args[0])) return null;
        // Свои аргументы команды — до первого «--урл/настройки ASP.NET», их передаём построителю приложения.
        var own = args.Skip(1).TakeWhile(a => !a.StartsWith("--urls") && !a.StartsWith("--environment")).ToArray();
        return new CliCommand(args[0], own, args.Skip(1 + own.Length).ToArray());
    }

    private static async Task<bool> PrepareDatabaseAsync(WebApplication app)
    {
        var store = app.Services.GetRequiredService<DbConnectionStore>();
        if (store.ConnectionString is null)
        {
            Console.Error.WriteLine("Подключение к базе не задано: ConnectionStrings__Site или config/connection.json.");
            return false;
        }
        Console.WriteLine($"База: {store.Describe()}");
        await DbBootstrap.EnsureDatabaseExistsAsync(store.ConnectionString, CancellationToken.None);
        await DbBootstrap.MigrateAndSeedAsync(app.Services.GetRequiredService<IDbContextFactory<SiteDbContext>>(),
            app.Services.GetRequiredService<SiteSeeder>(), app.Logger, CancellationToken.None);
        store.State = DbState.Ready;
        return true;
    }

    public static async Task<int> RunAsync(CliCommand cmd, WebApplication app)
    {
        try
        {
            if (!await PrepareDatabaseAsync(app)) return 2;
            switch (cmd.Name)
            {
                case "migrate":
                    Console.WriteLine("База готова: миграции применены, содержимое на месте.");
                    return 0;

                case "reset-password":
                    if (cmd.Args.Length < 2) { Console.Error.WriteLine("Использование: reset-password <логин> <пароль>"); return 1; }
                    await app.Services.GetRequiredService<EditorAccounts>().ResetFromCliAsync(cmd.Args[0], cmd.Args[1]);
                    Console.WriteLine($"Пароль редактора «{cmd.Args[0]}» задан.");
                    return 0;

                case "apply-layout":
                {
                    if (cmd.Args.Length < 1) { Console.Error.WriteLine("Использование: apply-layout <ключ|файл.json> [--mode theme|pages|all]"); return 1; }
                    var layouts = app.Services.GetRequiredService<LayoutService>();
                    var source = cmd.Args[0];
                    var package = File.Exists(source) ? LayoutPackage.Parse(await File.ReadAllTextAsync(source)) : await layouts.LoadAsync("builtin:" + source);
                    var mode = cmd.Option("--mode") switch { "theme" => ApplyMode.ThemeOnly, "pages" => ApplyMode.ThemeAndPages, _ => ApplyMode.Everything };
                    await layouts.ApplyAsync(package, mode, "командная строка");
                    Console.WriteLine($"Вёрстка «{package.Name}» применена ({mode}). Прежний сайт сохранён резервной вёрсткой.");
                    return 0;
                }

                case "backup":
                {
                    var output = cmd.Option("--out") ?? $"site-backup-{DateTime.UtcNow:yyyyMMdd-HHmm}.json";
                    var package = await app.Services.GetRequiredService<LayoutService>().ExportAsync("Резервная копия сайта", $"Выгружено {SiteTime.Format(DateTime.UtcNow)}");
                    await File.WriteAllTextAsync(output, package.ToJson());
                    Console.WriteLine($"Сайт выгружен в {Path.GetFullPath(output)}");
                    return 0;
                }
            }
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ОШИБКА: " + ex.Message);
            return 3;
        }
    }

    // ─────────────── Статический экспорт ───────────────

    [GeneratedRegex(@"(?<attr>\b(?:href|src|action|poster)=[""'])(?<url>/(?!/)[^""'#?]*)(?<rest>[^""']*)")]
    private static partial Regex AttrUrl();

    [GeneratedRegex(@"url\((?<q>['""]?)(?<url>/(?!/)[^'"")?#]*)(?<rest>[^'"")]*)\k<q>\)")]
    private static partial Regex CssUrl();

    public static async Task<int> ExportAsync(CliCommand cmd, WebApplication app)
    {
        var output = Path.GetFullPath(cmd.Option("--out") ?? "static-site");
        var basePath = "/" + (cmd.Option("--base-path") ?? "/").Trim('/');
        if (basePath != "/") basePath += "/";
        try
        {
            if (!await PrepareDatabaseAsync(app)) return 2;
            app.Urls.Clear();
            app.Urls.Add("http://127.0.0.1:0");
            await app.StartAsync();
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            using var http = new HttpClient { BaseAddress = new Uri(address) };

            if (Directory.Exists(output)) Directory.Delete(output, recursive: true);
            Directory.CreateDirectory(output);

            var store = app.Services.GetRequiredService<SiteStore>();
            var pages = new List<string>(await store.PublishedPathsAsync());
            pages.AddRange((await store.ArticlesAsync()).Select(a => "/articles/" + a.Slug));
            var assets = new HashSet<string>();
            var renames = new Dictionary<string, string>();

            // 1. Ресурсы (css, js, картинки): собираем ссылки со страниц, качаем; у /media/{id} добавляем расширение,
            //    иначе GitHub Pages отдаст картинку без правильного типа.
            var html = new Dictionary<string, string>();
            foreach (var page in pages.Append("/not-found"))
            {
                var resp = await http.GetAsync(page);
                if (page != "/not-found" && !resp.IsSuccessStatusCode) { Console.Error.WriteLine($"{page}: {(int)resp.StatusCode}"); return 4; }
                var text = await resp.Content.ReadAsStringAsync();
                html[page] = text;
                foreach (Match m in AttrUrl().Matches(text)) assets.Add(m.Groups["url"].Value);
                foreach (Match m in CssUrl().Matches(text)) assets.Add(m.Groups["url"].Value);
            }
            var pageSet = pages.ToHashSet();
            // Скачиваем только файлы: /media/{id} и пути с расширением (css, js, svg…). Ссылки на страницы, которых нет в этой
            // вёрстке, остаются ссылками.
            static bool IsFile(string url) => url.StartsWith("/media/") || Path.HasExtension(url.Split('?')[0]);
            var queue = new Queue<string>(assets.Where(a => !pageSet.Contains(a) && IsFile(a) && !a.StartsWith("/admin") && !a.StartsWith("/api")));
            var done = new HashSet<string>();
            while (queue.TryDequeue(out var asset))
            {
                if (!done.Add(asset)) continue;
                var resp = await http.GetAsync(asset);
                if (!resp.IsSuccessStatusCode)
                {
                    // Без стилей, скриптов или картинок копия бесполезна — останавливаемся, чтобы проверка это поймала.
                    Console.Error.WriteLine($"ОШИБКА экспорта: {asset} — {(int)resp.StatusCode}. Запускайте из папки проекта или установленного сайта (там, где wwwroot).");
                    return 5;
                }
                var bytes = await resp.Content.ReadAsByteArrayAsync();
                var target = asset;
                if (asset.StartsWith("/media/"))
                {
                    var ext = resp.Content.Headers.ContentType?.MediaType switch
                    {
                        "image/png" => ".png", "image/gif" => ".gif", "image/webp" => ".webp", _ => ".jpg",
                    };
                    target = "/media/" + asset["/media/".Length..].Split('/')[0] + ext;
                    renames[asset] = target;
                }
                if (resp.Content.Headers.ContentType?.MediaType == "text/css")
                {
                    var css = System.Text.Encoding.UTF8.GetString(bytes);
                    foreach (Match m in CssUrl().Matches(css)) queue.Enqueue(m.Groups["url"].Value);
                    bytes = System.Text.Encoding.UTF8.GetBytes(Rewrite(css, basePath, renames));
                }
                Write(output, target, bytes);
            }

            // 2. Страницы: ссылки — с префиксом репозитория, адрес /audit → audit/index.html.
            var staticMeta = "<meta name=\"site-static\" content=\"1\">";
            // Переключатель вариантов на предпросмотре: --variants "Название=/путь/;Название 2=/путь2/".
            if (cmd.Option("--variants") is { Length: > 0 } variants)
                staticMeta += $"<meta name=\"site-variants\" content=\"{System.Net.WebUtility.HtmlEncode(variants)}\">";
            foreach (var (page, text) in html)
            {
                var rewritten = Rewrite(text, basePath, renames).Replace("</head>", staticMeta + "</head>");
                var file = page == "/not-found" ? "/404.html" : page == "/" ? "/index.html" : page + "/index.html";
                Write(output, file, System.Text.Encoding.UTF8.GetBytes(rewritten));
            }
            await File.WriteAllTextAsync(Path.Combine(output, ".nojekyll"), "");
            Console.WriteLine($"Статическая копия: {pages.Count} страниц, {done.Count} файлов → {output} (префикс {basePath})");
            await app.StopAsync();
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ОШИБКА экспорта: " + ex);
            return 3;
        }
    }

    private static string Rewrite(string text, string basePath, IReadOnlyDictionary<string, string> renames)
    {
        string Map(string url) => basePath.TrimEnd('/') + (renames.TryGetValue(url, out var r) ? r : url);
        text = AttrUrl().Replace(text, m => m.Groups["attr"].Value + Map(m.Groups["url"].Value) + m.Groups["rest"].Value);
        text = CssUrl().Replace(text, m => "url(" + m.Groups["q"].Value + Map(m.Groups["url"].Value) + m.Groups["rest"].Value + m.Groups["q"].Value + ")");
        return text;
    }

    private static void Write(string root, string path, byte[] bytes)
    {
        var full = Path.Combine(root, path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, bytes);
    }
}
