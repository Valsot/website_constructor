using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SiteConstructor.Web.Site;

namespace SiteConstructor.Web.Data;

public enum DbState { NotConfigured, Connecting, Ready, Failed }

/// <summary>
/// Подключение к PostgreSQL. Откуда берётся (по порядку):
/// 1) ConnectionStrings:Site — user-secrets, переменная окружения ConnectionStrings__Site, appsettings;
/// 2) файл config/connection.json — его пишет установщик или страница первичной настройки /ustanovka.
/// Папка config при переустановке и обновлении не трогается.
/// </summary>
public sealed class DbConnectionStore
{
    public const string SetupPath = "/ustanovka";
    private const string FileName = "connection.json";

    private readonly string? _fromConfig;
    private readonly string _filePath;
    private string? _connectionString;

    public DbConnectionStore(IConfiguration configuration, IWebHostEnvironment env)
    {
        ConfigDirectory = ResolveConfigDirectory(configuration, env);
        _filePath = Path.Combine(ConfigDirectory, FileName);
        _fromConfig = configuration.GetConnectionString("Site");
        _connectionString = string.IsNullOrWhiteSpace(_fromConfig) ? ReadFile() : _fromConfig;
        State = _connectionString is null ? DbState.NotConfigured : DbState.Connecting;
    }

    public static string ResolveConfigDirectory(IConfiguration configuration, IWebHostEnvironment env) =>
        Path.GetFullPath(configuration["Site:ConfigDirectory"] ?? Path.Combine(env.ContentRootPath, "config"));

    public string ConfigDirectory { get; }
    public DbState State { get; set; }
    public string? LastError { get; set; }
    public string? ConnectionString => _connectionString;
    /// <summary>Подключение задано в конфигурации программы, а не файлом: страница настройки его не меняет.</summary>
    public bool IsFromConfiguration => !string.IsNullOrWhiteSpace(_fromConfig);

    /// <summary>Описание подключения без пароля — для страницы настройки и журнала.</summary>
    public string Describe()
    {
        if (_connectionString is null) return "не задано";
        var b = new NpgsqlConnectionStringBuilder(_connectionString);
        return $"{b.Username}@{b.Host}:{b.Port}/{b.Database}";
    }

    private string? ReadFile()
    {
        if (!File.Exists(_filePath)) return null;
        var doc = JsonSerializer.Deserialize<ConnectionFile>(File.ReadAllText(_filePath));
        return string.IsNullOrWhiteSpace(doc?.ConnectionString) ? null : doc.ConnectionString;
    }

    public void Save(string connectionString)
    {
        Directory.CreateDirectory(ConfigDirectory);
        File.WriteAllText(_filePath, JsonSerializer.Serialize(new ConnectionFile(connectionString), new JsonSerializerOptions { WriteIndented = true }));
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(_filePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        _connectionString = connectionString;
    }

    private sealed record ConnectionFile(string ConnectionString);

    public static string Build(string host, int port, string database, string user, string password) =>
        new NpgsqlConnectionStringBuilder
        {
            Host = host, Port = port, Database = database, Username = user, Password = password,
            Timeout = 10, CommandTimeout = 60,
        }.ConnectionString;
}

/// <summary>Фабрика контекста по текущему подключению. Пока подключения нет — бросает понятную ошибку.</summary>
public sealed class SiteDbContextFactory(DbConnectionStore store) : IDbContextFactory<SiteDbContext>
{
    public SiteDbContext CreateDbContext()
    {
        var cs = store.ConnectionString ?? throw new InvalidOperationException("Подключение к базе данных не настроено.");
        var options = new DbContextOptionsBuilder<SiteDbContext>();
        SiteDbContext.Configure(options, cs);
        return new SiteDbContext(options.Options);
    }
}

/// <summary>
/// Подготовка базы: создать базу, если её нет (и есть права), применить миграции, наполнить пустую базу
/// встроенной вёрсткой. Всё идемпотентно — повторный запуск или переустановка ничего не ломают.
/// </summary>
public static class DbBootstrap
{
    public static async Task EnsureDatabaseExistsAsync(string connectionString, CancellationToken ct)
    {
        var target = new NpgsqlConnectionStringBuilder(connectionString);
        var dbName = target.Database ?? throw new InvalidOperationException("В подключении не указана база.");
        try
        {
            await using var probe = new NpgsqlConnection(connectionString);
            await probe.OpenAsync(ct);
            return;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidCatalogName)
        {
            // Базы нет — создаём ниже.
        }

        var admin = new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres", Pooling = false };
        await using var conn = new NpgsqlConnection(admin.ConnectionString);
        await conn.OpenAsync(ct);
        // Имя базы нельзя передать параметром — экранируем как идентификатор.
        var quoted = "\"" + dbName.Replace("\"", "\"\"") + "\"";
        await using var cmd = new NpgsqlCommand($"CREATE DATABASE {quoted} ENCODING 'UTF8' TEMPLATE template0", conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public static async Task MigrateAndSeedAsync(IDbContextFactory<SiteDbContext> factory, SiteSeeder seeder, ILogger logger, CancellationToken ct)
    {
        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
            if (pending.Count > 0)
            {
                logger.LogInformation("Применяю миграции базы: {Migrations}", string.Join(", ", pending));
                await db.Database.MigrateAsync(ct);
            }
        }
        await seeder.SeedIfEmptyAsync(ct);
    }
}

/// <summary>Фоновое подключение к базе при запуске; при ошибке — повтор каждые 30 секунд.</summary>
public sealed class DbStartupService(DbConnectionStore store, IDbContextFactory<SiteDbContext> factory, SiteSeeder seeder,
    SiteCache cache, ILogger<DbStartupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            if (store.ConnectionString is null || store.State == DbState.Ready)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                continue;
            }
            try
            {
                store.State = DbState.Connecting;
                await DbBootstrap.EnsureDatabaseExistsAsync(store.ConnectionString, stoppingToken);
                await DbBootstrap.MigrateAndSeedAsync(factory, seeder, logger, stoppingToken);
                cache.Invalidate();
                store.State = DbState.Ready;
                store.LastError = null;
                logger.LogInformation("База данных готова: {Db}", store.Describe());
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                store.State = DbState.Failed;
                store.LastError = ex.Message;
                logger.LogWarning("Нет связи с базой {Db}: {Error}. Повтор через 30 с.", store.Describe(), ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            }
        }
    }
}
