using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Endpoints;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using SiteConstructor.Web;
using SiteConstructor.Web.Admin;
using SiteConstructor.Web.Components;
using SiteConstructor.Web.Data;
using SiteConstructor.Web.Site;

// Команды обслуживания (их вызывает установщик и CI): migrate, reset-password, apply-layout, export. См. Cli.cs.
var command = Cli.Parse(args);
// Корень содержимого (папка с wwwroot): текущая папка, а если в ней нет wwwroot — папка программы.
// Так установленный сайт и его команды работают, откуда бы их ни запустили.
var builderArgs = command?.RemainingArgs ?? args;
var contentRoot = Directory.Exists(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot")) || !Directory.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot"))
    ? null : AppContext.BaseDirectory;
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = builderArgs, ContentRootPath = contentRoot });

// Служба Windows «SiteConstructor» или служба systemd — по тому, как запущен процесс (установщик настраивает).
builder.Host.UseWindowsService(o => o.ServiceName = "SiteConstructor");
builder.Host.UseSystemd();

var configDirectory = DbConnectionStore.ResolveConfigDirectory(builder.Configuration, builder.Environment);
// Ключи шифрования куки входа и антифорджери — в config/keys: переживают перезапуск и переустановку.
var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("SiteConstructor")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(configDirectory, "keys")));
if (OperatingSystem.IsWindows())
    dataProtection.ProtectKeysWithDpapi();

var logDirectory = builder.Configuration["Logging:File:Directory"];
if (!string.IsNullOrWhiteSpace(logDirectory))
    builder.Logging.AddProvider(new FileLoggerProvider(Path.Combine(builder.Environment.ContentRootPath, logDirectory)));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<DbConnectionStore>();
builder.Services.AddSingleton<IDbContextFactory<SiteDbContext>, SiteDbContextFactory>();
builder.Services.AddSingleton<SiteCache>();
builder.Services.AddSingleton<SiteStore>();
builder.Services.AddSingleton<ISiteData>(sp => sp.GetRequiredService<SiteStore>());
builder.Services.AddSingleton<SiteSeeder>();
builder.Services.AddSingleton<LayoutService>();
builder.Services.AddSingleton<PageService>();
builder.Services.AddSingleton<SettingsService>();
builder.Services.AddSingleton<ArticleService>();
builder.Services.AddSingleton<LeadService>();
builder.Services.AddSingleton<MediaLibrary>();
builder.Services.AddScoped<IMediaCatalog, ServerMediaCatalog>();
builder.Services.AddSingleton<EditorAccounts>();
builder.Services.AddSingleton<LoginThrottle>();
builder.Services.AddSingleton<LeadThrottle>();
if (command is null)
    builder.Services.AddHostedService<DbStartupService>();

builder.Services.AddAuthentication(AdminAuth.Scheme).AddCookie(AdminAuth.Scheme, o =>
{
    o.Cookie.Name = ".SiteConstructor.Admin";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    o.LoginPath = AdminAuth.LoginPath;
    o.AccessDeniedPath = AdminAuth.LoginPath;
    o.ExpireTimeSpan = TimeSpan.FromHours(12);
    o.SlidingExpiration = true;
    // Отключённый редактор теряет доступ при следующем запросе.
    o.Events.OnValidatePrincipal = async ctx =>
    {
        var id = int.TryParse(ctx.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var v) ? v : 0;
        var accounts = ctx.HttpContext.RequestServices.GetRequiredService<EditorAccounts>();
        if (id == 0 || !await accounts.IsActiveAsync(id))
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(AdminAuth.Scheme);
        }
    };
});
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddWebEncoders(o => o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));
builder.Services.AddRazorComponents().AddInteractiveServerComponents(o => o.DetailedErrors = builder.Environment.IsDevelopment());
// Загрузка картинок в медиатеку идёт через канал SignalR: поднимаем лимит сообщения.
builder.Services.AddSignalR(o => o.MaximumReceiveMessageSize = 1024 * 1024);
// За обратным прокси (nginx, IIS) берём настоящий адрес и схему клиента.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

if (command is not null && command.Name != "export")
{
    Environment.ExitCode = await Cli.RunAsync(command, app);
    return;
}

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/error", createScopeForErrors: true);
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    if (!context.Request.Path.StartsWithSegments("/admin/preview"))
        context.Response.Headers.XFrameOptions = "SAMEORIGIN";
    await next();
});

// Статика — до выбора маршрута: иначе её перехватил бы маршрут страниц «/{*path}».
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// Пока база не готова, страницы ведут на первичную настройку (или показывают «сайт запускается»).
app.Use(async (context, next) =>
{
    var store = context.RequestServices.GetRequiredService<DbConnectionStore>();
    var path = context.Request.Path;
    var endpoint = context.GetEndpoint();
    var isPage = endpoint is null || endpoint.Metadata.GetMetadata<ComponentTypeMetadata>() is not null
        || path.StartsWithSegments("/api") || path.StartsWithSegments("/media") || path.Equals("/sitemap.xml");
    if (store.State == DbState.Ready || !isPage || path.StartsWithSegments(DbConnectionStore.SetupPath)
        || path.StartsWithSegments("/_blazor") || path.StartsWithSegments("/_framework"))
    {
        try
        {
            await next();
        }
        catch (Exception ex) when (SiteCache.IsDatabaseUnavailable(ex) && !context.Response.HasStarted)
        {
            app.Logger.LogWarning("Нет связи с базой при запросе {Path}: {Error}", path, ex.Message);
            store.State = DbState.Failed;
            await WaitPage.WriteAsync(context, 15, "Нет связи с базой данных", "Сайт не может получить данные. Попробуем снова через 15 секунд.");
        }
        return;
    }
    if (store.State is DbState.Connecting || store.State == DbState.Failed && store.ConnectionString is not null && !SetupAccess.IsLocal(context))
    {
        await WaitPage.WriteAsync(context, 5, "Сайт запускается", "Подключаемся к базе данных. Страница обновится сама.");
        return;
    }
    context.Response.Redirect(DbConnectionStore.SetupPath);
});

app.MapMediaEndpoints();
app.MapSeoEndpoints();
app.MapLeadEndpoints();
app.MapPost(AdminAuth.LogoutPath, async (HttpContext context, IAntiforgery antiforgery) =>
{
    if (!await antiforgery.IsRequestValidAsync(context)) return Results.BadRequest();
    await context.SignOutAsync(AdminAuth.Scheme);
    return Results.LocalRedirect(AdminAuth.LoginPath);
});
app.MapLayoutDownload();

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

if (command is { Name: "export" })
{
    Environment.ExitCode = await Cli.ExportAsync(command, app);
    return;
}

await app.RunAsync();
