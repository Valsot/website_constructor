using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using SiteConstructor.Web.Admin;
using SiteConstructor.Web.Data;

namespace SiteConstructor.Web.Site;

public static class WaitPage
{
    /// <summary>Простая страница 503 без БД и без скриптов: обновится сама через <paramref name="seconds"/> секунд.</summary>
    public static Task WriteAsync(HttpContext context, int seconds, string title, string text)
    {
        context.Response.Clear();
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.RetryAfter = seconds.ToString();
        context.Response.ContentType = "text/html; charset=utf-8";
        return context.Response.WriteAsync(
            $"<!DOCTYPE html><html lang=\"ru\"><head><meta charset=\"utf-8\"><meta http-equiv=\"refresh\" content=\"{seconds}\">" +
            $"<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>{title}</title></head>" +
            "<body style=\"font-family:system-ui,sans-serif;max-width:560px;margin:15vh auto;padding:0 16px;color:#16162b\">" +
            $"<h1 style=\"font-weight:600\">{title}</h1><p>{text}</p></body></html>");
    }
}

/// <summary>Страница первичной настройки базы открывается только с этого же компьютера (или если разрешено в настройках).</summary>
public static class SetupAccess
{
    public static bool IsLocal(HttpContext context)
    {
        var ip = context.Connection.RemoteIpAddress;
        if (ip is null) return true;
        if (context.RequestServices.GetRequiredService<IConfiguration>().GetValue<bool>("Site:AllowRemoteSetup")) return true;
        return IPAddress.IsLoopback(ip) || ip.Equals(context.Connection.LocalIpAddress);
    }
}

/// <summary>Не больше 5 заявок с одного адреса за 10 минут — защита от спама.</summary>
public sealed class LeadThrottle(TimeProvider clock)
{
    private readonly ConcurrentDictionary<string, List<DateTimeOffset>> _hits = new();

    public bool Allow(string key)
    {
        var now = clock.GetUtcNow();
        var list = _hits.GetOrAdd(key, _ => []);
        lock (list)
        {
            list.RemoveAll(t => now - t > TimeSpan.FromMinutes(10));
            if (list.Count >= 5) return false;
            list.Add(now);
            return true;
        }
    }
}

public static class SiteEndpoints
{
    public static void MapSeoEndpoints(this WebApplication app)
    {
        app.MapGet("/robots.txt", (HttpContext ctx) =>
        {
            var baseUrl = $"{ctx.Request.Scheme}://{ctx.Request.Host}";
            return Results.Text($"User-agent: *\nDisallow: /admin\nDisallow: /ustanovka\nDisallow: /api\n\nSitemap: {baseUrl}/sitemap.xml\n", "text/plain; charset=utf-8");
        });

        app.MapGet("/sitemap.xml", async (HttpContext ctx, SiteStore store) =>
        {
            var baseUrl = $"{ctx.Request.Scheme}://{ctx.Request.Host}";
            var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">\n");
            foreach (var path in await store.PublishedPathsAsync())
                sb.Append("  <url><loc>").Append(WebUtility.HtmlEncode(baseUrl + path)).Append("</loc></url>\n");
            foreach (var a in await store.ArticlesAsync())
                sb.Append("  <url><loc>").Append(WebUtility.HtmlEncode($"{baseUrl}/articles/{a.Slug}"))
                  .Append("</loc><lastmod>").Append(a.PublishedOn.ToString("yyyy-MM-dd")).Append("</lastmod></url>\n");
            sb.Append("</urlset>\n");
            return Results.Text(sb.ToString(), "application/xml; charset=utf-8");
        });
    }

    public static void MapLeadEndpoints(this WebApplication app)
    {
        // Форма заявки. Работает и без JavaScript (обычная отправка формы → возврат на страницу с ?sent=1),
        // и через fetch из site.js (ответ JSON). Антифорджери не нужен: подделать «чужую» заявку — не угроза,
        // а от спама защищают скрытое поле-ловушка и ограничение по адресу.
        app.MapPost("/api/leads", async (HttpContext ctx, LeadService leads, LeadThrottle throttle) =>
        {
            var form = await ctx.Request.ReadFormAsync();
            var wantsJson = ctx.Request.Headers.Accept.ToString().Contains("application/json");
            var page = form["page"].ToString();
            if (!page.StartsWith('/') || page.StartsWith("//")) page = "/";

            IResult Reply(bool ok, string? error) => wantsJson
                ? Results.Json(new { ok, error }, statusCode: ok ? 200 : 400)
                : Results.LocalRedirect(page + (page.Contains('?') ? "&" : "?") + (ok ? "sent=1" : "error=" + Uri.EscapeDataString(error ?? "")) + "#contact");

            // Ловушка для ботов: поле скрыто от людей. Боту отвечаем «успешно», чтобы он не пробовал снова.
            if (!string.IsNullOrEmpty(form["website"])) return Reply(true, null);
            if (form["consent"] != "on" && form["consent"] != "true")
                return Reply(false, "Нужно согласие на обработку персональных данных.");
            var input = new LeadInput(form["name"].ToString(), form["phone"].ToString(), form["email"].ToString(), form["message"].ToString(), page);
            if (LeadService.Validate(input) is { } error) return Reply(false, error);
            if (!throttle.Allow(ctx.Connection.RemoteIpAddress?.ToString() ?? "?"))
                return Reply(false, "Слишком много заявок подряд. Попробуйте через несколько минут или позвоните нам.");
            await leads.AddAsync(input);
            return Reply(true, null);
        }).DisableAntiforgery();
    }

    public static void MapLayoutDownload(this WebApplication app)
    {
        // Скачать вёрстку файлом (только для вошедших редакторов).
        app.MapGet("/admin/layouts/download", async (string key, HttpContext ctx, LayoutService layouts) =>
        {
            var auth = await ctx.AuthenticateAsync(AdminAuth.Scheme);
            if (!auth.Succeeded) return Results.Redirect(AdminAuth.LoginPath);
            LayoutPackage package;
            if (key == "current")
                package = await layouts.ExportAsync("Текущий сайт", $"Выгружено {SiteTime.Format(DateTime.UtcNow)}");
            else
                package = await layouts.LoadAsync(key);
            var name = ArticleService.Slugify(package.Name);
            if (name.Length == 0) name = "vyorstka";
            return Results.File(Encoding.UTF8.GetBytes(package.ToJson()), "application/json", $"{name}-{DateTime.UtcNow:yyyyMMdd-HHmm}.json");
        });
    }
}

/// <summary>Журнал в файлы logs/site-ГГГГ-ММ-ДД.log (для службы на сервере без консоли).</summary>
public sealed class FileLoggerProvider(string directory) : ILoggerProvider
{
    private readonly object _lock = new();

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public void Dispose() { }

    private void Write(string line)
    {
        lock (_lock)
        {
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, $"site-{DateTime.UtcNow:yyyy-MM-dd}.log"), line + Environment.NewLine);
        }
    }

    private sealed class FileLogger(FileLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information && (logLevel >= LogLevel.Warning || category.StartsWith("SiteConstructor"));
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var line = $"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}Z [{logLevel}] {category}: {formatter(state, exception)}";
            if (exception is not null) line += Environment.NewLine + exception;
            try { owner.Write(line); } catch (IOException) { }
        }
    }
}
