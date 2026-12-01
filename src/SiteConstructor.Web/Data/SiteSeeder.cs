using Microsoft.EntityFrameworkCore;
using SiteConstructor.Web.Site;

namespace SiteConstructor.Web.Data;

/// <summary>
/// Наполнение пустой базы встроенной вёрсткой. Срабатывает, только если в базе нет ни одной страницы,
/// поэтому переустановка и обновление не перезаписывают содержимое клиента.
/// Если пропала только строка настроек — восстанавливаются настройки и тема из исходной вёрстки.
/// </summary>
public sealed class SiteSeeder(IDbContextFactory<SiteDbContext> dbFactory, LayoutService layouts, IConfiguration configuration, ILogger<SiteSeeder> logger)
{
    public async Task SeedIfEmptyAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var key = configuration["Site:InitialLayout"] ?? BuiltInLayouts.DefaultKey;
        var layout = BuiltInLayouts.Get(key) ?? BuiltInLayouts.Get(BuiltInLayouts.DefaultKey)!;

        if (!await db.Pages.AnyAsync(ct))
        {
            logger.LogInformation("База пустая — наполняю вёрсткой «{Name}».", layout.Name);
            await layouts.ApplyAsync(layout.Build(), ApplyMode.Everything, by: "установщик", backup: false);
            return;
        }
        if (!await db.Settings.AnyAsync(ct))
        {
            logger.LogWarning("Нет настроек сайта — восстанавливаю тему и настройки из вёрстки «{Name}».", layout.Name);
            await layouts.ApplyAsync(layout.Build(), ApplyMode.ThemeOnly, by: "установщик", backup: false);
        }
    }
}
