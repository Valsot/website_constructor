namespace SiteConstructor.Web.Data;

// Все даты — UTC (timestamptz в PostgreSQL). Показываем в Europe/Moscow (см. Site/SiteTime.cs).

/// <summary>Страница сайта: адрес и свойства. Содержимое — в версиях (<see cref="PageVersion"/>).</summary>
public sealed class Page
{
    public int Id { get; set; }
    /// <summary>Адрес: «/», «/audit», «/articles». Латиница, цифры, дефис.</summary>
    public string Path { get; set; } = "/";
    public string Title { get; set; } = "";
    /// <summary>Описание для поисковиков (meta description).</summary>
    public string Description { get; set; } = "";
    /// <summary>Снята с публикации — сайт отвечает 404, черновик и версии сохраняются.</summary>
    public bool IsPublished { get; set; } = true;
    public int SortOrder { get; set; }
    /// <summary>Свойства страницы (своё меню в шапке и т. п.), JSON <see cref="Blocks.PageOptions"/>.</summary>
    public string OptionsJson { get; set; } = "{}";
    public DateTime CreatedAt { get; set; }
    public List<PageVersion> Versions { get; set; } = [];
}

public enum PageVersionStatus { Draft, Published, Archived }

/// <summary>
/// Версия страницы. Правится только черновик (Draft). «Опубликовать» делает его Published, прежняя опубликованная
/// становится Archived — к ней можно откатиться.
/// </summary>
public sealed class PageVersion
{
    public int Id { get; set; }
    public int PageId { get; set; }
    public Page Page { get; set; } = null!;
    public PageVersionStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    public string? PublishedBy { get; set; }
    /// <summary>Пометка к версии: «Вёрстка «Форвард» применена», «Откат к версии от …».</summary>
    public string? Note { get; set; }
    public List<Block> Blocks { get; set; } = [];
}

/// <summary>Блок страницы. Настройки — JSON в текстовой колонке, класс настроек — по <see cref="Type"/> (Blocks/BlockTypes.cs).</summary>
public sealed class Block
{
    public int Id { get; set; }
    public int PageVersionId { get; set; }
    public PageVersion PageVersion { get; set; } = null!;
    public string Type { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsVisible { get; set; } = true;
    /// <summary>Фон блока из палитры темы: "" (по умолчанию), white, muted, tint, dark.</summary>
    public string Style { get; set; } = "";
    /// <summary>Якорь для ссылок меню (#services). Пусто — без якоря.</summary>
    public string Anchor { get; set; } = "";
    public string Data { get; set; } = "{}";
}

/// <summary>Настройки сайта: одна строка. Общие данные (контакты, меню, подвал) и тема оформления — JSON.</summary>
public sealed class SiteSettingsRow
{
    public int Id { get; set; }
    public string SettingsJson { get; set; } = "{}";
    public string ThemeJson { get; set; } = "{}";
    public DateTime UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}

/// <summary>Картинка медиатеки. Файл хранится в БД (bytea), отдаётся по /media/{id} с долгим кэшем.</summary>
public sealed class MediaFile
{
    public int Id { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long Size { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public string Alt { get; set; } = "";
    /// <summary>SHA-256 содержимого: одинаковый файл не хранится дважды.</summary>
    public string Hash { get; set; } = "";
    public byte[] Content { get; set; } = [];
    public DateTime CreatedAt { get; set; }
}

/// <summary>Статья блога. Текст — в упрощённой разметке (Site/MiniMarkup.cs), HTML не принимается.</summary>
public sealed class Article
{
    public int Id { get; set; }
    public string Slug { get; set; } = "";
    public string Title { get; set; } = "";
    public string Excerpt { get; set; } = "";
    public string Lead { get; set; } = "";
    public string Body { get; set; } = "";
    public string CoverImage { get; set; } = "";
    public DateOnly PublishedOn { get; set; }
    public int ReadMinutes { get; set; } = 5;
    public bool IsPublished { get; set; }
    public string SeoDescription { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public enum LeadStatus { New, InWork, Done, Spam }

/// <summary>Заявка с формы сайта.</summary>
public sealed class Lead
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string Message { get; set; } = "";
    /// <summary>Страница, с которой пришла заявка.</summary>
    public string SourcePage { get; set; } = "";
    public LeadStatus Status { get; set; }
    public string Note { get; set; } = "";
}

/// <summary>Учётная запись редактора админки. Пароль — хеш PasswordHasher (PBKDF2).</summary>
public sealed class Editor
{
    public int Id { get; set; }
    public string Login { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime? LastLoginAt { get; set; }
}

public enum LayoutKind { Saved, AutoBackup }

/// <summary>
/// Сохранённая вёрстка: снимок всего сайта (тема, настройки, страницы с блоками, картинки) в одном JSON-пакете
/// (<see cref="Site.LayoutPackage"/>). Её можно применить, скачать файлом и загрузить на другой сайт.
/// Встроенные вёрстки лежат в коде (Site/BuiltInLayouts.cs), в таблицу не пишутся.
/// </summary>
public sealed class SavedLayout
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public LayoutKind Kind { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public string PackageJson { get; set; } = "{}";
}
