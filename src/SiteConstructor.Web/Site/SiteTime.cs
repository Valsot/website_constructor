using System.Globalization;

namespace SiteConstructor.Web.Site;

/// <summary>Время храним в UTC, показываем по Москве.</summary>
public static class SiteTime
{
    public static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    private static readonly TimeZoneInfo Moscow = FindMoscow();

    private static TimeZoneInfo FindMoscow()
    {
        foreach (var id in new[] { "Europe/Moscow", "Russian Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("MSK", TimeSpan.FromHours(3), "Москва", "Москва");
    }

    public static DateTime ToMoscow(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Moscow);

    public static string Format(DateTime utc) => ToMoscow(utc).ToString("dd.MM.yyyy HH:mm", Ru);

    /// <summary>«23 ноября 2026».</summary>
    public static string LongDate(DateOnly d) => d.ToString("d MMMM yyyy", Ru);

    /// <summary>«7 минут», «4 минуты», «1 минута».</summary>
    public static string Minutes(int n)
    {
        var mod10 = n % 10;
        var mod100 = n % 100;
        var word = mod10 == 1 && mod100 != 11 ? "минута"
            : mod10 is >= 2 and <= 4 && mod100 is < 12 or > 14 ? "минуты"
            : "минут";
        return $"{n} {word}";
    }

    public static DateOnly TodayMoscow(TimeProvider clock) => DateOnly.FromDateTime(ToMoscow(clock.GetUtcNow().UtcDateTime));
}

/// <summary>Телефоны: показываем как ввели, ссылку tel: собираем в E.164 (+79991234567).</summary>
public static class Phones
{
    public static string ToTel(string? display)
    {
        var digits = new string((display ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length == 11 && digits[0] == '8') digits = "7" + digits[1..];
        if (digits.Length == 10) digits = "7" + digits;
        return digits.Length == 0 ? "" : "tel:+" + digits;
    }

    public static string? Normalize(string? input)
    {
        var tel = ToTel(input);
        return tel.Length is >= 12 and <= 20 ? tel[4..] : null;
    }
}
