using System.Text.Json.Serialization;

namespace Moodleskema.Core;

public static class AppInfo
{
    public const string Version = "1.0.0";
    public const string UserAgent = "moodleskema/" + Version + " (+https://github.com/Bilmpz/moodleskema.exe)";
}

public enum EventKind
{
    /// <summary>Has a start and an end: a lecture, exercise, project meeting …</summary>
    Lesson,
    /// <summary>Zero length: an assignment that is due, a quiz that closes.</summary>
    Deadline,
    /// <summary>A whole day without a time.</summary>
    AllDay,
}

public sealed record CalendarEvent(
    string Uid,
    string Title,
    DateTimeOffset Start,
    DateTimeOffset End,
    EventKind Kind,
    string? Course = null,
    string? Location = null,
    string? Description = null)
{
    public bool IsLesson => Kind == EventKind.Lesson;
    public bool IsDeadline => Kind == EventKind.Deadline;
}

/// <summary>Everything one fetch of the calendar gave.</summary>
public sealed record Snapshot(DateTimeOffset FetchedAt, IReadOnlyList<CalendarEvent> Events);

public sealed record Settings
{
    /// <summary>The personal export link from Moodle: Kalender → Importér eller eksportér → Eksportér kalender.</summary>
    public string CalendarUrl { get; init; } = "";
    public int ReminderMinutes { get; init; } = 15;
    public bool NotifyLessons { get; init; } = true;
    public bool NotifyChanges { get; init; } = true;
    public bool NotifyDeadlines { get; init; } = true;
    public int DeadlineDays { get; init; } = 7;
    public int RefreshMinutes { get; init; } = 15;

    public static readonly int[] ReminderChoices = { 5, 10, 15, 30 };

    [JsonIgnore]
    public bool HasCalendar => CalendarLink.TryNormalize(CalendarUrl, out _);

    public Settings Normalized() => this with
    {
        CalendarUrl = CalendarLink.TryNormalize(CalendarUrl, out var url) ? url : "",
        ReminderMinutes = Math.Clamp(ReminderMinutes, 1, 120),
        DeadlineDays = Math.Clamp(DeadlineDays, 1, 30),
        RefreshMinutes = Math.Clamp(RefreshMinutes, 5, 120),
    };
}

/// <summary>Checks and cleans the calendar link a user pastes in.</summary>
public static class CalendarLink
{
    /// <summary>Accepts https and webcal links (webcal is turned into https). Anything else is refused.</summary>
    public static bool TryNormalize(string? text, out string url)
    {
        url = "";
        var value = text?.Trim() ?? "";
        if (value.Length == 0) return false;
        if (value.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) value = "https://" + value["webcal://".Length..];
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.Host)) return false;
        url = uri.AbsoluteUri;
        return true;
    }

    /// <summary>The link without its query string, so the personal token never lands in a log or an error.</summary>
    public static string Mask(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return "(ugyldigt link)";
        return $"{uri.Scheme}://{uri.Host}{uri.AbsolutePath}" + (uri.Query.Length > 0 ? "?…" : "");
    }

    /// <summary>The calendar page on the same Moodle site as the link, or null if it is not a Moodle link.</summary>
    public static string? MoodleCalendarPage(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        var path = uri.AbsolutePath;
        var at = path.IndexOf("/calendar/", StringComparison.OrdinalIgnoreCase);
        if (at < 0) return null;
        return $"{uri.Scheme}://{uri.Host}{path[..at]}/calendar/view.php?view=upcoming";
    }
}
