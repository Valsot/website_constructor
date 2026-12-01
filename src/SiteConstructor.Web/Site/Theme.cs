using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SiteConstructor.Web.Site;

/// <summary>Превращает <see cref="ThemeSettings"/> в CSS-переменные и ссылку на шрифты.</summary>
public static partial class Theme
{
    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex ColorPattern();

    public static bool IsColor(string? value) => value is not null && ColorPattern().IsMatch(value);

    private static string Color(string? value, string fallback) => IsColor(value) ? value!.ToLowerInvariant() : fallback;

    public static (string Heading, string Body, string GoogleFontsUrl) Fonts(FontChoice choice) => choice switch
    {
        FontChoice.Playfair => ("\"Playfair Display\", Georgia, serif", "Inter, Arial, sans-serif",
            "https://fonts.googleapis.com/css2?family=Inter:wght@400;500;600;700&family=Playfair+Display:ital,wght@0,500;0,600;0,700;1,500;1,600&display=swap"),
        FontChoice.PtSerif => ("\"PT Serif\", Georgia, serif", "\"PT Sans\", Arial, sans-serif",
            "https://fonts.googleapis.com/css2?family=PT+Sans:wght@400;700&family=PT+Serif:ital,wght@0,400;0,700;1,400;1,700&display=swap"),
        FontChoice.Manrope => ("Manrope, Arial, sans-serif", "Manrope, Arial, sans-serif",
            "https://fonts.googleapis.com/css2?family=Manrope:wght@400;500;600;700;800&display=swap"),
        FontChoice.Montserrat => ("Montserrat, Arial, sans-serif", "Montserrat, Arial, sans-serif",
            "https://fonts.googleapis.com/css2?family=Montserrat:ital,wght@0,400;0,500;0,600;0,700;1,600&display=swap"),
        // Как в образце: у Fraunces и DM Sans нет кириллицы, русские буквы рисуются запасными Times New Roman и Arial.
        _ => ("Fraunces, \"Times New Roman\", Georgia, serif", "\"DM Sans\", Arial, sans-serif",
            "https://fonts.googleapis.com/css2?family=DM+Sans:opsz,wght@9..40,400;9..40,500;9..40,600;9..40,700&family=Fraunces:ital,opsz,wght@0,9..144,500;0,9..144,600;0,9..144,700;1,9..144,500;1,9..144,600&display=swap"),
    };

    /// <summary>Блок :root с переменными темы. Значения проверены (цвета — только #RRGGBB, числа — в пределах).</summary>
    public static string ToCss(ThemeSettings t)
    {
        var d = new ThemeSettings();
        var fonts = Fonts(t.Fonts);
        var radius = Math.Clamp(t.Radius, 0, 40);
        var width = Math.Clamp(t.ContainerWidth, 1000, 1400);
        var sb = new StringBuilder(":root{");
        void Var(string name, string value) => sb.Append("--").Append(name).Append(':').Append(value).Append(';');
        Var("primary", Color(t.Primary, d.Primary));
        Var("primary-end", Color(t.PrimaryEnd, d.PrimaryEnd));
        Var("dark", Color(t.Dark, d.Dark));
        Var("bg", Color(t.Background, d.Background));
        Var("muted-bg", Color(t.Muted, d.Muted));
        Var("text", Color(t.Text, d.Text));
        Var("text-muted", Color(t.TextMuted, d.TextMuted));
        Var("border", Color(t.Border, d.Border));
        Var("positive", Color(t.Positive, d.Positive));
        Var("font-heading", fonts.Heading);
        Var("font-body", fonts.Body);
        Var("radius", radius.ToString(CultureInfo.InvariantCulture) + "px");
        Var("container", width.ToString(CultureInfo.InvariantCulture) + "px");
        sb.Append('}');
        return sb.ToString();
    }

    /// <summary>Контраст двух цветов по WCAG (1…21). Админка предупреждает, если текст на фоне меньше 4,5.</summary>
    public static double Contrast(string a, string b)
    {
        static double Lum(string hex)
        {
            double Ch(int i)
            {
                var c = int.Parse(hex.AsSpan(1 + i * 2, 2), NumberStyles.HexNumber) / 255.0;
                return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Ch(0) + 0.7152 * Ch(1) + 0.0722 * Ch(2);
        }
        if (!IsColor(a) || !IsColor(b)) return 21;
        var (l1, l2) = (Lum(a), Lum(b));
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }
}
