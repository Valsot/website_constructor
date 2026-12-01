using System.Text.Json;
using System.Text.Json.Nodes;
using SiteConstructor.Web.Blocks;

namespace SiteConstructor.Web.Site;

public sealed record BuiltInLayout(string Key, string Name, string Description, Func<LayoutPackage> Build);

/// <summary>
/// Встроенные вёрстки — в коде, поэтому они есть в любой установке, даже после очистки базы.
/// Первая — исходная: ею наполняется пустая база. Содержимое демонстрационное (вымышленная компания),
/// заменяется на своё в админке.
/// </summary>
public static class BuiltInLayouts
{
    public const string DefaultKey = "forward";

    public static readonly IReadOnlyList<BuiltInLayout> All =
    [
        new(DefaultKey, "Форвард — фиолетовая",
            "Как в образце info-forvard.ru: обложка с иллюстрацией и карточками, услуги с ценами, команда, этапы, цифры, отзывы, заявка, вопросы, статьи. Страницы: главная, услуга, статьи, политика.",
            () => DemoContent.Forward(Themes.Violet(), "Форвард — фиолетовая")),
        new("forward-emerald", "Форвард — изумрудная",
            "Та же структура в зелёной палитре со шрифтами PT Serif и PT Sans.",
            () => DemoContent.Forward(Themes.Emerald(), "Форвард — изумрудная")),
        new("compact", "Компактная лендинг-страница",
            "Короткая главная: обложка с пунктами, преимущества в две колонки, этапы, заявка и вопросы. Тёмно-синяя палитра, шрифт Manrope.",
            () => DemoContent.Compact(Themes.Navy(), "Компактная лендинг-страница")),
    ];

    public static BuiltInLayout? Get(string key) => All.FirstOrDefault(l => l.Key == key);

    internal static JsonObject ToNode<T>(T value) => JsonSerializer.SerializeToNode(value, BlockTypes.Json)!.AsObject();
}

internal static class Themes
{
    public static ThemeSettings Violet() => new();

    public static ThemeSettings Emerald() => new()
    {
        Primary = "#047857", PrimaryEnd = "#10b981", Dark = "#0b1f1a", Background = "#f9fbfa", Muted = "#f3f7f5",
        Text = "#11231d", TextMuted = "#5f6f69", Border = "#e3ebe7", Fonts = FontChoice.PtSerif, Radius = 20,
    };

    public static ThemeSettings Navy() => new()
    {
        Primary = "#1d4ed8", PrimaryEnd = "#3b82f6", Dark = "#0b1324", Background = "#fafbfd", Muted = "#f3f5f9",
        Text = "#0f172a", TextMuted = "#5b6478", Border = "#e5e8ef", Fonts = FontChoice.Manrope, Radius = 16,
    };
}
