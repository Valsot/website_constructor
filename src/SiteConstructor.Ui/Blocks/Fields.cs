namespace SiteConstructor.Web.Blocks;

/// <summary>Как поле показывается в форме админки.</summary>
public enum FieldKind
{
    /// <summary>Однострочный текст.</summary>
    Text,
    /// <summary>Многострочный текст без разметки.</summary>
    Multiline,
    /// <summary>Текст с упрощённой разметкой (Site/MiniMarkup.cs): абзацы, **жирный**, *курсив*, [ссылка](адрес), списки, ## заголовки.</summary>
    Markup,
    /// <summary>Строка заголовка: *звёздочками* выделяется акцентная часть.</summary>
    Heading,
    /// <summary>Картинка из медиатеки (/media/{id}) или встроенная (/img/...).</summary>
    Image,
    /// <summary>Адрес ссылки: /страница, #якорь, https://…, tel:, mailto:.</summary>
    Link,
    /// <summary>Значок из набора (Site/Icons.cs).</summary>
    Icon,
    /// <summary>Цвет #RRGGBB.</summary>
    Color,
    /// <summary>Список строк: каждая строка — отдельный пункт.</summary>
    Lines,
}

/// <summary>
/// Подпись и вид поля в форме админки. Форму строит Components/Admin/ObjectEditor.razor по этим атрибутам,
/// поэтому новый тип блока не требует своей формы: достаточно класса настроек и компонента отрисовки.
/// Свойства без атрибута в форме не показываются.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class FieldAttribute(string label) : Attribute
{
    public string Label { get; } = label;
    public FieldKind Kind { get; init; } = FieldKind.Text;
    public string? Hint { get; init; }
    /// <summary>Группа полей (заголовок раздела в форме).</summary>
    public string? Group { get; init; }
    /// <summary>Для списков: подпись одного элемента («Услуга», «Шаг»).</summary>
    public string? ItemLabel { get; init; }
    public int MaxLength { get; init; } = 0;
    /// <summary>Показывать поле только при этом значении свойства Variant (имя значения перечисления).</summary>
    public string? OnlyFor { get; init; }
}

/// <summary>Подпись значения перечисления в форме.</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class OptionAttribute(string label) : Attribute
{
    public string Label { get; } = label;
}

/// <summary>Пункт меню / ссылка.</summary>
public sealed class LinkItem
{
    [Field("Текст")] public string Text { get; set; } = "";
    [Field("Ссылка", Kind = FieldKind.Link)] public string Link { get; set; } = "";

    public LinkItem() { }
    public LinkItem(string text, string link) { Text = text; Link = link; }
}

/// <summary>Свойства страницы, которые не относятся к блокам.</summary>
public sealed class PageOptions
{
    [Field("Своё меню в шапке", ItemLabel = "Пункт", Hint = "Если пусто — общее меню из настроек сайта. Удобно для посадочных страниц: ссылки на блоки этой страницы (#services).")]
    public List<LinkItem> Menu { get; set; } = [];

    [Field("Текст кнопки в шапке", Hint = "Пусто — как в настройках сайта.")]
    public string HeaderButtonText { get; set; } = "";

    [Field("Ссылка кнопки в шапке", Kind = FieldKind.Link)]
    public string HeaderButtonLink { get; set; } = "";
}
