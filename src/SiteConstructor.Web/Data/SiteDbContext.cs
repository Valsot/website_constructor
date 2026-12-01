using Microsoft.EntityFrameworkCore;

namespace SiteConstructor.Web.Data;

/// <summary>
/// База сайта (PostgreSQL). Все таблицы — в схеме <c>site</c>, история миграций — <c>site.__EFMigrationsHistory</c>,
/// чтобы сайт мог жить в общей базе с другими программами.
/// </summary>
public sealed class SiteDbContext(DbContextOptions<SiteDbContext> options) : DbContext(options)
{
    public const string Schema = "site";

    public DbSet<Page> Pages => Set<Page>();
    public DbSet<PageVersion> PageVersions => Set<PageVersion>();
    public DbSet<Block> Blocks => Set<Block>();
    public DbSet<SiteSettingsRow> Settings => Set<SiteSettingsRow>();
    public DbSet<MediaFile> MediaFiles => Set<MediaFile>();
    public DbSet<Article> Articles => Set<Article>();
    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<Editor> Editors => Set<Editor>();
    public DbSet<SavedLayout> Layouts => Set<SavedLayout>();

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, o => o.MigrationsHistoryTable("__EFMigrationsHistory", Schema));

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema(Schema);

        b.Entity<Page>(e =>
        {
            e.Property(x => x.Path).HasMaxLength(200);
            e.HasIndex(x => x.Path).IsUnique();
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Description).HasMaxLength(500);
        });

        b.Entity<PageVersion>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.PublishedBy).HasMaxLength(100);
            e.Property(x => x.Note).HasMaxLength(300);
            e.HasIndex(x => new { x.PageId, x.Status });
            e.HasOne(x => x.Page).WithMany(x => x.Versions).HasForeignKey(x => x.PageId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Block>(e =>
        {
            e.Property(x => x.Type).HasMaxLength(50);
            e.Property(x => x.Style).HasMaxLength(20);
            e.Property(x => x.Anchor).HasMaxLength(50);
            e.HasOne(x => x.PageVersion).WithMany(x => x.Blocks).HasForeignKey(x => x.PageVersionId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SiteSettingsRow>(e => e.Property(x => x.UpdatedBy).HasMaxLength(100));

        b.Entity<MediaFile>(e =>
        {
            e.Property(x => x.FileName).HasMaxLength(200);
            e.Property(x => x.ContentType).HasMaxLength(50);
            e.Property(x => x.Alt).HasMaxLength(300);
            e.Property(x => x.Hash).HasMaxLength(64);
            e.HasIndex(x => x.Hash);
        });

        b.Entity<Article>(e =>
        {
            e.Property(x => x.Slug).HasMaxLength(150);
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Excerpt).HasMaxLength(1000);
            e.Property(x => x.Lead).HasMaxLength(2000);
            e.Property(x => x.CoverImage).HasMaxLength(300);
            e.Property(x => x.SeoDescription).HasMaxLength(500);
        });

        b.Entity<Lead>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(30);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Message).HasMaxLength(2000);
            e.Property(x => x.SourcePage).HasMaxLength(200);
            e.Property(x => x.Note).HasMaxLength(1000);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.CreatedAt);
        });

        b.Entity<Editor>(e =>
        {
            e.Property(x => x.Login).HasMaxLength(100);
            e.HasIndex(x => x.Login).IsUnique();
            e.Property(x => x.DisplayName).HasMaxLength(100);
            e.Property(x => x.PasswordHash).HasMaxLength(300);
        });

        b.Entity<SavedLayout>(e =>
        {
            e.ToTable("Layouts");
            e.Property(x => x.Name).HasMaxLength(150);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.CreatedBy).HasMaxLength(100);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        });
    }
}

/// <summary>Для dotnet ef: строка подключения к локальной базе разработки.</summary>
public sealed class DesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<SiteDbContext>
{
    public SiteDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SiteDbContext>();
        SiteDbContext.Configure(options, "Host=localhost;Database=site_design;Username=postgres;Password=postgres");
        return new SiteDbContext(options.Options);
    }
}
