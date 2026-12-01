using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using SiteConstructor.Web.Components.Blocks;

namespace SiteConstructor.Web.Blocks;

/// <summary>
/// Тип блока: ключ в БД, название и описание для редактора, класс настроек и компонент отрисовки.
/// Новый тип: класс настроек с [Field] в BlockSettings.cs, компонент в Components/Blocks, строка в <see cref="BlockTypes.All"/>.
/// Форма редактора строится сама по атрибутам.
/// </summary>
public sealed record BlockType(string Key, string Title, string Description, string Icon, Type SettingsType, Type ComponentType, string DefaultAnchor = "")
{
    public object Deserialize(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, SettingsType, BlockTypes.Json) ?? Create();
        }
        catch (JsonException)
        {
            return Create();
        }
    }

    public object Create() => Activator.CreateInstance(SettingsType)!;
}

public static class BlockTypes
{
    /// <summary>JSON настроек: camelCase, кириллица как есть (так JSON в БД и в файлах вёрсток читается глазами), перечисления строками.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        Converters = { new JsonStringEnumConverter() },
    };

    public static readonly IReadOnlyList<BlockType> List =
    [
        new("hero", "Обложка", "Первый экран: заголовок, кнопки, иллюстрация, карточки с цифрами", "layers", typeof(HeroBlock), typeof(HeroView), "hero"),
        new("page-title", "Заголовок страницы", "Крупный заголовок и подзаголовок для внутренних страниц", "file-text", typeof(PageTitleBlock), typeof(PageTitleView)),
        new("services", "Услуги и цены", "Карточки услуг со сроком, ценой и ссылкой", "briefcase", typeof(ServicesBlock), typeof(ServicesView), "services"),
        new("team", "Команда", "Карточки людей с фактами, цитата и метки", "user-check", typeof(TeamBlock), typeof(TeamView), "team"),
        new("clients", "Клиенты", "Бегущая строка с названиями клиентов", "building", typeof(ClientsBlock), typeof(ClientsView), "clients"),
        new("steps", "Этапы работы", "Нумерованные шаги, часть выделена цветом", "list-checks", typeof(StepsBlock), typeof(StepsView), "process"),
        new("features", "Преимущества", "Сетка карточек со значками, три варианта вёрстки", "award", typeof(FeaturesBlock), typeof(FeaturesView)),
        new("callout", "Призыв", "Светлая плашка с текстом и кнопкой", "message", typeof(CalloutBlock), typeof(CalloutView)),
        new("stats", "Цифры", "Тёмные карточки с крупными числами", "chart", typeof(StatsBlock), typeof(StatsView)),
        new("reviews", "Отзывы", "Лента отзывов с прокруткой по кругу", "quote", typeof(ReviewsBlock), typeof(ReviewsView), "reviews"),
        new("contact", "Заявка и контакты", "Форма заявки и карточка с телефоном, почтой, адресом", "phone", typeof(ContactBlock), typeof(ContactView), "contact"),
        new("faq", "Вопросы и ответы", "Раскрывающийся список вопросов", "help", typeof(FaqBlock), typeof(FaqView), "faq"),
        new("articles", "Статьи", "Последние статьи из раздела «Статьи»", "book", typeof(ArticlesBlock), typeof(ArticlesView), "articles"),
        new("text", "Текст", "Заголовок и текст с простой разметкой", "file-text", typeof(TextBlock), typeof(TextView)),
    ];

    public static readonly IReadOnlyDictionary<string, BlockType> All = List.ToDictionary(t => t.Key);

    public static BlockType? Find(string key) => All.GetValueOrDefault(key);

    public static string KeyOf(Type settingsType) => List.Single(t => t.SettingsType == settingsType).Key;

    public static string Serialize(object settings) => JsonSerializer.Serialize(settings, settings.GetType(), Json);

    /// <summary>Фоны блока: значение в БД → подпись в редакторе.</summary>
    public static readonly IReadOnlyList<(string Key, string Title)> Styles =
    [
        ("", "Как задумано блоком"),
        ("white", "Белый"),
        ("muted", "Светло-серый"),
        ("tint", "Светлый фирменный"),
        ("dark", "Тёмный"),
    ];
}
