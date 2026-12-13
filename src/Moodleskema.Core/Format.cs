using System.Globalization;

namespace Moodleskema.Core;

/// <summary>Danish text for times, days and countdowns.</summary>
public static class Format
{
    public static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");

    // Own short names: Windows and ICU abbreviate Danish weekdays differently ("ma." / "man.").
    private static readonly string[] ShortWeekdays = { "søn", "man", "tir", "ons", "tor", "fre", "lør" };

    public static DateTimeOffset InZone(DateTimeOffset time, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(time, zone);

    public static DateTime LocalDate(DateTimeOffset time, TimeZoneInfo zone) => InZone(time, zone).Date;

    /// <summary>14:05</summary>
    public static string Clock(DateTimeOffset time, TimeZoneInfo zone) => InZone(time, zone).ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>10:15–12:00</summary>
    public static string Range(DateTimeOffset start, DateTimeOffset end, TimeZoneInfo zone) => $"{Clock(start, zone)}–{Clock(end, zone)}";

    /// <summary>"mandag 14. december"</summary>
    public static string LongDay(DateTimeOffset time, TimeZoneInfo zone) => InZone(time, zone).ToString("dddd d. MMMM", Danish);

    /// <summary>"i dag", "i morgen", or "tir 15/12".</summary>
    public static string Day(DateTimeOffset time, DateTimeOffset now, TimeZoneInfo zone)
    {
        var day = LocalDate(time, zone);
        var today = LocalDate(now, zone);
        if (day == today) return "i dag";
        if (day == today.AddDays(1)) return "i morgen";
        var local = InZone(time, zone);
        return $"{ShortWeekdays[(int)local.DayOfWeek]} {local.Day}/{local.Month}";
    }

    /// <summary>"i dag 23:59", "i morgen 10:15", "tir 15/12 08:15".</summary>
    public static string DayAndClock(DateTimeOffset time, DateTimeOffset now, TimeZoneInfo zone) => $"{Day(time, now, zone)} {Clock(time, zone)}";

    /// <summary>A rounded duration: "1 min", "25 min", "1 t 5 min", "3 t", "2 dage".</summary>
    public static string Duration(TimeSpan span)
    {
        if (span < TimeSpan.Zero) span = TimeSpan.Zero;
        var minutes = (int)Math.Ceiling(span.TotalMinutes);
        if (minutes < 60) return $"{Math.Max(1, minutes)} min";
        if (minutes < 48 * 60)
        {
            var hours = minutes / 60;
            var rest = minutes % 60;
            if (hours >= 10 || rest == 0) return $"{(int)Math.Round(minutes / 60.0, MidpointRounding.AwayFromZero)} t";
            return $"{hours} t {rest} min";
        }
        var days = (int)Math.Round(span.TotalDays, MidpointRounding.AwayFromZero);
        return $"{days} dage";
    }

    /// <summary>"om 25 min" for something ahead, "nu" for something that has started.</summary>
    public static string Until(DateTimeOffset time, DateTimeOffset now) => time <= now ? "nu" : $"om {Duration(time - now)}";

    public static string Truncate(string text, int max)
    {
        if (text.Length <= max) return text;
        return max <= 1 ? text[..max] : text[..(max - 1)].TrimEnd() + "…";
    }

    /// <summary>"OOP · 0.2.13" — the parts that are present, joined.</summary>
    public static string Join(params string?[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));

    /// <summary>First letter upper case: "om 5 min" → "Om 5 min".</summary>
    public static string Capitalize(string text) => text.Length == 0 ? text : char.ToUpper(text[0], Danish) + text[1..];
}
