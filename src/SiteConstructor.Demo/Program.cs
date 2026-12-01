using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using SiteConstructor.Demo;
using SiteConstructor.Web.Site;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Адреса картинок и стилей сайта (/img/…, /css/…) — от адреса приложения: на GitHub Pages это /репозиторий/demo/.
SiteInfo.AssetPrefix = new Uri(builder.HostEnvironment.BaseAddress).AbsolutePath.TrimEnd('/');

builder.Services.AddSingleton<DemoState>();
builder.Services.AddSingleton<ISiteData, DemoSiteData>();
builder.Services.AddSingleton<IMediaCatalog, DemoMediaCatalog>();

await builder.Build().RunAsync();
