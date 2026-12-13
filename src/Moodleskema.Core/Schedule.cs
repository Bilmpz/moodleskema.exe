namespace Moodleskema.Core;

/// <summary>What the icon by the clock shows, in order of importance from the top.</summary>
public enum IconStatus
{
    /// <summary>No calendar link yet.</summary>
    Setup,
    /// <summary>No data (not fetched yet, or the last good fetch is too old).</summary>
    Unknown,
    /// <summary>A lesson is going on right now.</summary>
    Now,
    /// <summary>The next lesson starts within the reminder time (at least 15 minutes).</summary>
    Soon,
    /// <summary>Something is due within 24 hours.</summary>
    Deadline,
    /// <summary>There is more teaching later today.</summary>
    Today,
    /// <summary>Nothing more today.</summary>
    Free,
}

/// <summary>Picks out the current, next, today's and tomorrow's lessons and the coming deadlines.</summary>
public static class Schedule
{
    public static readonly TimeSpan UrgentDeadline = TimeSpan.FromHours(24);
    public static readonly TimeSpan MinimumSoon = TimeSpan.FromMinutes(15);

    /// <summary>The lesson going on now. With overlapping lessons, the one that ends first.</summary>
    public static CalendarEvent? Current(IEnumerable<CalendarEvent> events, DateTimeOffset now) =>
        events.Where(e => e.IsLesson && e.Start <= now && e.End > now)
            .OrderBy(e => e.End).ThenBy(e => e.Start)
            .FirstOrDefault();

    /// <summary>The first lesson that has not started yet.</summary>
    public static CalendarEvent? Next(IEnumerable<CalendarEvent> events, DateTimeOffset now) =>
        events.Where(e => e.IsLesson && e.Start > now)
            .OrderBy(e => e.Start).ThenBy(e => e.End)
            .FirstOrDefault();

    /// <summary>Lessons and whole-day events on one local day, all-day first, then by start.</summary>
    public static List<CalendarEvent> OnDay(IEnumerable<CalendarEvent> events, DateTime day, TimeZoneInfo zone) =>
        events.Where(e => !e.IsDeadline && Format.LocalDate(e.Start, zone) == day.Date)
            .OrderBy(e => e.Kind == EventKind.AllDay ? 0 : 1)
            .ThenBy(e => e.Start).ThenBy(e => e.End)
            .ToList();

    /// <summary>The first day after today that has a lesson, or null.</summary>
    public static DateTime? NextTeachingDay(IEnumerable<CalendarEvent> events, DateTimeOffset now, TimeZoneInfo zone)
    {
        var today = Format.LocalDate(now, zone);
        var first = events.Where(e => e.IsLesson && Format.LocalDate(e.Start, zone) > today)
            .OrderBy(e => e.Start)
            .FirstOrDefault();
        return first is null ? null : Format.LocalDate(first.Start, zone);
    }

    /// <summary>Deadlines from now and <paramref name="days"/> days ahead, soonest first.</summary>
    public static List<CalendarEvent> Deadlines(IEnumerable<CalendarEvent> events, DateTimeOffset now, int days) =>
        events.Where(e => e.IsDeadline && e.Start > now && e.Start <= now.AddDays(days))
            .OrderBy(e => e.Start).ThenBy(e => e.Title, StringComparer.CurrentCulture)
            .ToList();

    public static IconStatus Status(IReadOnlyList<CalendarEvent> events, DateTimeOffset now, TimeZoneInfo zone, int reminderMinutes)
    {
        if (Current(events, now) is not null) return IconStatus.Now;

        var next = Next(events, now);
        var nextToday = next is not null && Format.LocalDate(next.Start, zone) == Format.LocalDate(now, zone);
        var soon = TimeSpan.FromMinutes(Math.Max(reminderMinutes, MinimumSoon.TotalMinutes));
        if (nextToday && next!.Start - now <= soon) return IconStatus.Soon;

        if (events.Any(e => e.IsDeadline && e.Start > now && e.Start - now <= UrgentDeadline)) return IconStatus.Deadline;
        return nextToday ? IconStatus.Today : IconStatus.Free;
    }

    /// <summary>
    /// The one or two characters drawn on the icon: "nu" during a lesson, the start hour of the
    /// next lesson today ("8", "10"), "!" for a deadline within 24 hours, "–" when free.
    /// </summary>
    public static string IconText(IconStatus status, IReadOnlyList<CalendarEvent> events, DateTimeOffset now, TimeZoneInfo zone)
    {
        switch (status)
        {
            case IconStatus.Now:
                return "nu";
            case IconStatus.Soon:
            case IconStatus.Today:
                var next = Next(events, now);
                return next is null ? "–" : Format.InZone(next.Start, zone).Hour.ToString(System.Globalization.CultureInfo.InvariantCulture);
            case IconStatus.Deadline:
                return "!";
            case IconStatus.Setup:
                return "+";
            case IconStatus.Unknown:
                return "?";
            default:
                return "–";
        }
    }
}
