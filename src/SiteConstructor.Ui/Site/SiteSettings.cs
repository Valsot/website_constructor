using SiteConstructor.Web.Blocks;

namespace SiteConstructor.Web.Site;

/// <summary>Общие данные сайта: название, контакты, меню, подвал. Хранятся JSON в site.Settings.</summary>
public sealed class SiteSettings
{
    [Field("Название сайта", Group = "Основное", Hint = "Показывается во вкладке браузера и в поиске.")]
    public string SiteName { get; set; } = "Мой сайт";
    [Field("Логотип", Kind = FieldKind.Image, Group = "Основное")] public string Logo { get; set; } = "";
    [Field("Текст рядом с логотипом", Group = "Основное", Hint = "Пусто — только картинка. Без картинки — показывается этот текст.")]
    public string LogoText { get; set; } = "";
    [Field("Описание для поисковиков по умолчанию", Kind = FieldKind.Multiline, Group = "Основное")]
    public string DefaultDescription { get; set; } = "";

    [Field("Телефон", Group = "Контакты", Hint = "Как показывать: +7 (900) 000-00-00. Ссылка для звонка составится сама.")]
    public string Phone { get; set; } = "";
    [Field("Почта", Group = "Контакты")] public string Email { get; set; } = "";
    [Field("Адрес", Group = "Контакты")] public string Address { get; set; } = "";
    [Field("Уточнение адреса", Group = "Контакты", Hint = "Офис, этаж, бизнес-центр.")] public string AddressNote { get; set; } = "";
    [Field("Часы работы", Group = "Контакты")] public string WorkHours { get; set; } = "";
    [Field("Telegram", Kind = FieldKind.Link, Group = "Контакты", Hint = "https://t.me/…")] public string Telegram { get; set; } = "";
    [Field("WhatsApp", Kind = FieldKind.Link, Group = "Контакты", Hint = "https://wa.me/7…")] public string WhatsApp { get; set; } = "";

    [Field("Меню", ItemLabel = "Пункт", Group = "Шапка")] public List<LinkItem> Menu { get; set; } = [];
    [Field("Текст кнопки", Group = "Шапка")] public string HeaderButtonText { get; set; } = "Оставить заявку";
    [Field("Ссылка кнопки", Kind = FieldKind.Link, Group = "Шапка")] public string HeaderButtonLink { get; set; } = "#contact";

    [Field("Меню подвала", ItemLabel = "Пункт", Group = "Подвал")] public List<LinkItem> FooterMenu { get; set; } = [];
    [Field("Документы", ItemLabel = "Документ", Group = "Подвал", Hint = "Ссылки в нижней строке: политика, раскрытие информации.")]
    public List<LinkItem> FooterDocs { get; set; } = [];
    [Field("Реквизиты", Group = "Подвал", Hint = "ООО «…» · ОГРН … · ИНН …")] public string Requisites { get; set; } = "";

    [Field("Согласие под формой", Kind = FieldKind.Multiline, Group = "Заявки",
        Hint = "Текст рядом с галочкой. Ссылку на политику добавьте разметкой [политикой](/privacy).")]
    public string ConsentText { get; set; } = "Согласен(на) на обработку персональных данных в соответствии с [политикой](/privacy).";
    [Field("Ссылка на политику обработки данных", Kind = FieldKind.Link, Group = "Заявки")] public string PrivacyLink { get; set; } = "/privacy";
}

public enum FontChoice
{
    [Option("Fraunces + DM Sans (как в образце)")] Fraunces,
    [Option("Playfair Display + Inter")] Playfair,
    [Option("PT Serif + PT Sans")] PtSerif,
    [Option("Manrope (без засечек)")] Manrope,
    [Option("Montserrat (без засечек)")] Montserrat,
}

/// <summary>
/// Тема оформления: несколько опорных цветов, шрифты и скругление. Остальные оттенки CSS считает сам (color-mix),
/// поэтому смена 2–3 цветов перекрашивает весь сайт и не ломает читаемость.
/// </summary>
public sealed class ThemeSettings
{
    [Field("Основной цвет", Kind = FieldKind.Color, Group = "Цвета", Hint = "Кнопки, ссылки, значки, акцент в заголовках.")]
    public string Primary { get; set; } = "#5b21b6";
    [Field("Второй цвет градиента", Kind = FieldKind.Color, Group = "Цвета", Hint = "Конец градиента в значках и выделенных карточках.")]
    public string PrimaryEnd { get; set; } = "#7c3aed";
    [Field("Тёмный", Kind = FieldKind.Color, Group = "Цвета", Hint = "Тёмные кнопки и карточки с цифрами.")]
    public string Dark { get; set; } = "#110e1f";
    [Field("Фон страницы", Kind = FieldKind.Color, Group = "Цвета")] public string Background { get; set; } = "#fbfafc";
    [Field("Светло-серый фон блоков", Kind = FieldKind.Color, Group = "Цвета")] public string Muted { get; set; } = "#f8f8fb";
    [Field("Текст", Kind = FieldKind.Color, Group = "Цвета")] public string Text { get; set; } = "#16162b";
    [Field("Второстепенный текст", Kind = FieldKind.Color, Group = "Цвета")] public string TextMuted { get; set; } = "#6b6b80";
    [Field("Рамки", Kind = FieldKind.Color, Group = "Цвета")] public string Border { get; set; } = "#eaeaef";
    [Field("Цвет роста (+24%)", Kind = FieldKind.Color, Group = "Цвета")] public string Positive { get; set; } = "#16a34a";

    [Field("Шрифты", Group = "Шрифты и формы")] public FontChoice Fonts { get; set; } = FontChoice.Fraunces;
    [Field("Скругление карточек, px", Group = "Шрифты и формы", Hint = "0–40. В образце — 24.")] public int Radius { get; set; } = 24;
    [Field("Ширина контента, px", Group = "Шрифты и формы", Hint = "1000–1400. В образце — 1216.")] public int ContainerWidth { get; set; } = 1216;
    [Field("Анимация появления блоков", Group = "Шрифты и формы")] public bool Animations { get; set; } = true;
}
