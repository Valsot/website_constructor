using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SiteConstructor.Web.Blocks;
using SiteConstructor.Web.Data;

namespace SiteConstructor.Web.Site;

public sealed record PageRow(int Id, string Path, string Title, bool IsPublished, bool HasPublished, bool HasChanges, DateTime? PublishedAt, string? PublishedBy, int SortOrder);
public sealed record VersionRow(int Id, PageVersionStatus Status, DateTime CreatedAt, DateTime? PublishedAt, string? PublishedBy, string? Note, int BlockCount);
public sealed record EditBlock(int Id, string Type, bool IsVisible, string Style, string Anchor, object Settings);

public sealed record PageForEdit(
    int Id, string Path, string Title, string Description, bool IsPublished, PageOptions Options,
    int DraftId, bool HasChanges, bool HasPublished, IReadOnlyList<EditBlock> Blocks, IReadOnlyList<VersionRow> Versions);

/// <summary>
/// Редактор страниц. Правится только черновик: он создаётся при открытии страницы копией опубликованной версии.
/// «Опубликовать» делает черновик опубликованной версией, прежняя уходит в архив — к ней можно вернуться.
/// Посетители видят только опубликованные версии.
/// </summary>
public sealed partial class PageService(IDbContextFactory<SiteDbContext> dbFactory, SiteCache cache, TimeProvider clock)
{
    /// <summary>Адреса с собственным кодом и служебные — страницу из блоков туда не поставить.</summary>
    private static readonly string[] Reserved =
        ["/admin", "/ustanovka", "/media", "/api", "/css", "/js", "/img", "/fonts", "/not-found", "/error", "/_framework", "/_blazor", "/_content"];

    [GeneratedRegex("^/([a-z0-9-]+(/[a-z0-9-]+)*)?$")]
    private static partial Regex PathPattern();

    [GeneratedRegex("[^a-z0-9-]")]
    private static partial Regex AnchorJunk();

    public static string? ValidatePath(string path)
    {
        if (path.Length > 200 || !PathPattern().IsMatch(path))
            return "Адрес: начинается с «/», дальше латиница в нижнем регистре, цифры и дефис, части через «/». Например, /audit.";
        if (Reserved.Any(r => path == r || path.StartsWith(r + "/")) || path.StartsWith("/articles/"))
            return "Этот адрес занят служебной страницей.";
        return null;
    }

    public static string NormalizeAnchor(string? anchor)
    {
        var a = AnchorJunk().Replace((anchor ?? "").Trim().TrimStart('#').ToLowerInvariant(), "");
        return a.Length > 50 ? a[..50] : a;
    }

    public async Task<List<PageRow>> ListAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var pages = await db.Pages.AsNoTracking().OrderBy(p => p.SortOrder).ThenBy(p => p.Path).ToListAsync();
        var versions = await db.PageVersions.AsNoTracking().Where(v => v.Status != PageVersionStatus.Archived).Include(v => v.Blocks).ToListAsync();
        return pages.Select(p =>
        {
            var pub = versions.FirstOrDefault(v => v.PageId == p.Id && v.Status == PageVersionStatus.Published);
            var draft = versions.FirstOrDefault(v => v.PageId == p.Id && v.Status == PageVersionStatus.Draft);
            return new PageRow(p.Id, p.Path, p.Title, p.IsPublished, pub is not null, draft is not null && !SameContent(draft, pub), pub?.PublishedAt, pub?.PublishedBy, p.SortOrder);
        }).ToList();
    }

    private static string Fingerprint(PageVersion? v) => v is null ? "" :
        string.Join("\n", v.Blocks.OrderBy(b => b.SortOrder).Select(b => $"{b.Type}|{b.IsVisible}|{b.Style}|{b.Anchor}|{b.Data}"));

    private static bool SameContent(PageVersion? a, PageVersion? b) => Fingerprint(a) == Fingerprint(b);

    public async Task<int> CreateAsync(string path, string title, int? copyFromPageId)
    {
        if (ValidatePath(path) is { } error) throw new ArgumentException(error);
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await db.Pages.AnyAsync(p => p.Path == path)) throw new ArgumentException("Страница с таким адресом уже есть.");
        var now = clock.GetUtcNow().UtcDateTime;
        var page = new Page
        {
            Path = path, Title = title.Trim(), CreatedAt = now, IsPublished = true,
            SortOrder = (await db.Pages.MaxAsync(p => (int?)p.SortOrder) ?? 0) + 1,
        };
        var draft = new PageVersion { Status = PageVersionStatus.Draft, CreatedAt = now };
        if (copyFromPageId is int src)
        {
            var source = await db.PageVersions.AsNoTracking().Include(v => v.Blocks)
                .Where(v => v.PageId == src && v.Status != PageVersionStatus.Archived)
                .OrderBy(v => v.Status == PageVersionStatus.Draft ? 0 : 1).FirstOrDefaultAsync();
            if (source is not null) draft.Blocks = CopyBlocks(source.Blocks);
            page.OptionsJson = await db.Pages.Where(p => p.Id == src).Select(p => p.OptionsJson).FirstAsync();
        }
        else
        {
            draft.Blocks.Add(new Block { Type = "page-title", Data = BlockTypes.Serialize(new PageTitleBlock { Title = title.Trim() }) });
        }
        page.Versions.Add(draft);
        db.Pages.Add(page);
        await db.SaveChangesAsync();
        return page.Id;
    }

    private static List<Block> CopyBlocks(IEnumerable<Block> blocks) => blocks.OrderBy(b => b.SortOrder)
        .Select((b, i) => new Block { Type = b.Type, SortOrder = i, IsVisible = b.IsVisible, Style = b.Style, Anchor = b.Anchor, Data = b.Data })
        .ToList();

    /// <summary>Страница для редактора. Если черновика нет — создаётся копией опубликованной версии.</summary>
    public async Task<PageForEdit?> GetForEditAsync(int pageId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var page = await db.Pages.FirstOrDefaultAsync(p => p.Id == pageId);
        if (page is null) return null;
        var draft = await db.PageVersions.Include(v => v.Blocks).FirstOrDefaultAsync(v => v.PageId == pageId && v.Status == PageVersionStatus.Draft);
        var published = await db.PageVersions.AsNoTracking().Include(v => v.Blocks).FirstOrDefaultAsync(v => v.PageId == pageId && v.Status == PageVersionStatus.Published);
        if (draft is null)
        {
            draft = new PageVersion
            {
                PageId = pageId, Status = PageVersionStatus.Draft, CreatedAt = clock.GetUtcNow().UtcDateTime,
                Blocks = published is null ? [] : CopyBlocks(published.Blocks),
            };
            db.PageVersions.Add(draft);
            await db.SaveChangesAsync();
        }
        var versions = await db.PageVersions.AsNoTracking().Where(v => v.PageId == pageId && v.Status != PageVersionStatus.Draft)
            .OrderByDescending(v => v.PublishedAt ?? v.CreatedAt)
            .Select(v => new VersionRow(v.Id, v.Status, v.CreatedAt, v.PublishedAt, v.PublishedBy, v.Note, v.Blocks.Count)).Take(30).ToListAsync();
        var blocks = draft.Blocks.OrderBy(b => b.SortOrder)
            .Select(b => new EditBlock(b.Id, b.Type, b.IsVisible, b.Style, b.Anchor,
                BlockTypes.Find(b.Type)?.Deserialize(b.Data) ?? new object()))
            .ToList();
        return new PageForEdit(page.Id, page.Path, page.Title, page.Description, page.IsPublished, SiteStore.ReadJson<PageOptions>(page.OptionsJson),
            draft.Id, !SameContent(draft, published), published is not null, blocks, versions);
    }

    public async Task SaveBlockAsync(int blockId, object settings, string style, string anchor, bool visible)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var block = await DraftBlockAsync(db, blockId);
        block.Data = BlockTypes.Serialize(settings);
        block.Style = BlockTypes.Styles.Any(s => s.Key == style) ? style : "";
        block.Anchor = NormalizeAnchor(anchor);
        block.IsVisible = visible;
        await db.SaveChangesAsync();
    }

    private static async Task<Block> DraftBlockAsync(SiteDbContext db, int blockId)
    {
        var block = await db.Blocks.Include(b => b.PageVersion).FirstOrDefaultAsync(b => b.Id == blockId)
            ?? throw new InvalidOperationException("Блок не найден — возможно, страницу опубликовали в другой вкладке. Обновите страницу.");
        if (block.PageVersion.Status != PageVersionStatus.Draft)
            throw new InvalidOperationException("Править можно только черновик. Обновите страницу.");
        return block;
    }

    public async Task<int> AddBlockAsync(int draftId, string type, int position)
    {
        var bt = BlockTypes.Find(type) ?? throw new ArgumentException("Неизвестный тип блока.");
        await using var db = await dbFactory.CreateDbContextAsync();
        var blocks = await db.Blocks.Where(b => b.PageVersionId == draftId).OrderBy(b => b.SortOrder).ToListAsync();
        position = Math.Clamp(position, 0, blocks.Count);
        var usedAnchors = blocks.Select(b => b.Anchor).ToHashSet();
        var block = new Block
        {
            PageVersionId = draftId, Type = type, Data = BlockTypes.Serialize(bt.Create()),
            Anchor = bt.DefaultAnchor.Length > 0 && !usedAnchors.Contains(bt.DefaultAnchor) ? bt.DefaultAnchor : "",
        };
        blocks.Insert(position, block);
        for (var i = 0; i < blocks.Count; i++) blocks[i].SortOrder = i;
        db.Blocks.Add(block);
        await db.SaveChangesAsync();
        return block.Id;
    }

    public async Task<int> DuplicateBlockAsync(int blockId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var src = await DraftBlockAsync(db, blockId);
        var blocks = await db.Blocks.Where(b => b.PageVersionId == src.PageVersionId).OrderBy(b => b.SortOrder).ToListAsync();
        var copy = new Block { PageVersionId = src.PageVersionId, Type = src.Type, IsVisible = src.IsVisible, Style = src.Style, Anchor = "", Data = src.Data };
        blocks.Insert(blocks.FindIndex(b => b.Id == blockId) + 1, copy);
        for (var i = 0; i < blocks.Count; i++) blocks[i].SortOrder = i;
        db.Blocks.Add(copy);
        await db.SaveChangesAsync();
        return copy.Id;
    }

    public async Task DeleteBlockAsync(int blockId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var block = await DraftBlockAsync(db, blockId);
        db.Blocks.Remove(block);
        await db.SaveChangesAsync();
    }

    public async Task MoveBlockAsync(int blockId, int newIndex)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var block = await DraftBlockAsync(db, blockId);
        var blocks = await db.Blocks.Where(b => b.PageVersionId == block.PageVersionId).OrderBy(b => b.SortOrder).ToListAsync();
        var item = blocks.First(b => b.Id == blockId);
        blocks.Remove(item);
        blocks.Insert(Math.Clamp(newIndex, 0, blocks.Count), item);
        for (var i = 0; i < blocks.Count; i++) blocks[i].SortOrder = i;
        await db.SaveChangesAsync();
    }

    public async Task SetVisibleAsync(int blockId, bool visible)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var block = await DraftBlockAsync(db, blockId);
        block.IsVisible = visible;
        await db.SaveChangesAsync();
    }

    /// <summary>Свойства страницы действуют сразу (не через черновик): адрес, заголовок, описание, публикация, своё меню.</summary>
    public async Task UpdatePropsAsync(int pageId, string path, string title, string description, bool isPublished, PageOptions options)
    {
        if (ValidatePath(path) is { } error) throw new ArgumentException(error);
        await using var db = await dbFactory.CreateDbContextAsync();
        var page = await db.Pages.FirstAsync(p => p.Id == pageId);
        if (page.Path == "/" && path != "/") throw new ArgumentException("Адрес главной страницы менять нельзя.");
        if (path != page.Path && await db.Pages.AnyAsync(p => p.Path == path)) throw new ArgumentException("Страница с таким адресом уже есть.");
        if (page.Path == "/" && !isPublished) throw new ArgumentException("Главную страницу нельзя снять с публикации.");
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Укажите заголовок страницы.");
        page.Path = path;
        page.Title = title.Trim().Length > 200 ? title.Trim()[..200] : title.Trim();
        page.Description = description.Trim().Length > 500 ? description.Trim()[..500] : description.Trim();
        page.IsPublished = isPublished;
        page.OptionsJson = JsonSerializer.Serialize(options, BlockTypes.Json);
        await db.SaveChangesAsync();
        cache.Invalidate();
    }

    public async Task PublishAsync(int pageId, string? by)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var draft = await db.PageVersions.FirstOrDefaultAsync(v => v.PageId == pageId && v.Status == PageVersionStatus.Draft)
            ?? throw new InvalidOperationException("Черновика нет — публиковать нечего.");
        var now = clock.GetUtcNow().UtcDateTime;
        await db.PageVersions.Where(v => v.PageId == pageId && v.Status == PageVersionStatus.Published)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Status, PageVersionStatus.Archived));
        draft.Status = PageVersionStatus.Published;
        draft.PublishedAt = now;
        draft.PublishedBy = by;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        cache.Invalidate();
    }

    /// <summary>Отменить правки: черновик удаляется, при следующем открытии создаётся заново из опубликованной версии.</summary>
    public async Task DiscardDraftAsync(int pageId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.PageVersions.Where(v => v.PageId == pageId && v.Status == PageVersionStatus.Draft).ExecuteDeleteAsync();
    }

    /// <summary>Вернуть старую версию в черновик (затем её можно посмотреть и опубликовать).</summary>
    public async Task RestoreToDraftAsync(int versionId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var source = await db.PageVersions.AsNoTracking().Include(v => v.Blocks).FirstAsync(v => v.Id == versionId);
        await db.PageVersions.Where(v => v.PageId == source.PageId && v.Status == PageVersionStatus.Draft).ExecuteDeleteAsync();
        db.PageVersions.Add(new PageVersion
        {
            PageId = source.PageId, Status = PageVersionStatus.Draft, CreatedAt = clock.GetUtcNow().UtcDateTime,
            Note = $"Из версии от {SiteTime.Format(source.PublishedAt ?? source.CreatedAt)}",
            Blocks = CopyBlocks(source.Blocks),
        });
        await db.SaveChangesAsync();
    }

    public async Task DeleteAsync(int pageId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var page = await db.Pages.FirstAsync(p => p.Id == pageId);
        if (page.Path == "/") throw new InvalidOperationException("Главную страницу удалить нельзя.");
        db.Pages.Remove(page);
        await db.SaveChangesAsync();
        cache.Invalidate();
    }

    public async Task MovePageAsync(int pageId, int delta)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var pages = await db.Pages.OrderBy(p => p.SortOrder).ThenBy(p => p.Path).ToListAsync();
        var i = pages.FindIndex(p => p.Id == pageId);
        var j = Math.Clamp(i + delta, 0, pages.Count - 1);
        if (i < 0 || i == j) return;
        (pages[i], pages[j]) = (pages[j], pages[i]);
        for (var k = 0; k < pages.Count; k++) pages[k].SortOrder = k;
        await db.SaveChangesAsync();
        cache.Invalidate();
    }
}
