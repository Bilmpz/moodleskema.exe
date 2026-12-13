namespace Moodleskema.Core;

public sealed record Toast(string Title, string Text);

/// <summary>How an event looked last time, to tell when it was moved, changed room or disappeared.</summary>
public sealed record EventSignature(string Title, DateTimeOffset Start, DateTimeOffset End, string? Location, EventKind Kind, string? Course);

/// <summary>What has already been announced. Saved between runs in state.json.</summary>
public sealed class NotificationState
{
    /// <summary>False until the first successful fetch: the first calendar is the starting point, not news.</summary>
    public bool Baselined { get; set; }

    /// <summary>
    /// The end of the period the last fetch looked at. An event further out that comes into view
    /// later has not been "added", so it is only news if it starts before this.
    /// </summary>
    public DateTimeOffset CoveredUntil { get; set; }

    /// <summary>Upcoming events from the last fetch, by UID.</summary>
    public Dictionary<string, EventSignature> Known { get; set; } = new();

    /// <summary>Keys of lesson reminders already shown (UID|start), with the start, so old ones can be dropped.</summary>
    public Dictionary<string, DateTimeOffset> Reminded { get; set; } = new();

    /// <summary>Keys of 24-hour deadline warnings already shown (UID|due), with the due time.</summary>
    public Dictionary<string, DateTimeOffset> DeadlineWarned { get; set; } = new();
}

public static class NotificationPlanner
{
    /// <summary>How far ahead a change in the timetable is worth a message.</summary>
    public static readonly TimeSpan ChangeHorizon = TimeSpan.FromDays(14);

    /// <summary>
    /// After a fetch: compares the new calendar with the last one. Announces new, moved, changed-room
    /// and removed lessons and new deadlines within <see cref="ChangeHorizon"/>, then remembers the new calendar.
    /// </summary>
    public static List<Toast> PlanChanges(IReadOnlyList<CalendarEvent> events, Settings settings, NotificationState state, DateTimeOffset now, TimeZoneInfo zone)
    {
        var toasts = new List<Toast>();
        var horizon = now + ChangeHorizon;
        bool InWindow(DateTimeOffset start) => start > now && start <= horizon;

        var upcoming = events
            .Where(e => e.Kind != EventKind.AllDay && InWindow(e.Start))
            .GroupBy(e => e.Uid)
            .ToDictionary(g => g.Key, g => g.First());

        // A calendar that suddenly comes back (almost) empty is a bad answer, not a mass cancellation:
        // say nothing and keep the old picture, so a real change is still caught on the next good fetch.
        var previousInWindow = state.Known.Values.Count(s => InWindow(s.Start));
        if (state.Baselined && previousInWindow >= 3 && upcoming.Count < previousInWindow / 2) return toasts;

        if (state.Baselined && settings.NotifyChanges)
        {
            foreach (var item in upcoming.Values.OrderBy(e => e.Start))
            {
                if (!state.Known.TryGetValue(item.Uid, out var before))
                {
                    if (item.Start > state.CoveredUntil) continue;
                    toasts.Add(item.IsDeadline
                        ? new Toast("Ny deadline", Format.Join(item.Title, item.Course, Format.DayAndClock(item.Start, now, zone)))
                        : new Toast("Ny undervisning", Format.Join(item.Title, Format.DayAndClock(item.Start, now, zone), item.Location)));
                    continue;
                }
                if (before.Start != item.Start || (item.IsLesson && before.End != item.End))
                {
                    toasts.Add(item.IsDeadline
                        ? new Toast("Deadline flyttet", Format.Join(item.Title, $"nu {Format.DayAndClock(item.Start, now, zone)}"))
                        : new Toast("Undervisning flyttet", Format.Join(item.Title,
                            $"{Format.Day(item.Start, now, zone)} {Format.Range(item.Start, item.End, zone)}",
                            $"før {Format.DayAndClock(before.Start, now, zone)}")));
                    continue;
                }
                if (item.IsLesson && !string.Equals(Clean(before.Location), Clean(item.Location), StringComparison.OrdinalIgnoreCase))
                {
                    var room = item.Location is null ? "intet lokale angivet" : $"nu {item.Location}";
                    toasts.Add(new Toast("Nyt lokale", Format.Join(item.Title, Format.DayAndClock(item.Start, now, zone), room)));
                }
            }

            foreach (var (uid, before) in state.Known.OrderBy(k => k.Value.Start))
            {
                if (upcoming.ContainsKey(uid) || !InWindow(before.Start) || before.Kind != EventKind.Lesson) continue;
                toasts.Add(new Toast("Undervisning aflyst", Format.Join(before.Title, Format.DayAndClock(before.Start, now, zone), before.Location)));
            }
        }

        state.Known = upcoming.ToDictionary(
            kv => kv.Key,
            kv => new EventSignature(kv.Value.Title, kv.Value.Start, kv.Value.End, kv.Value.Location, kv.Value.Kind, kv.Value.Course));
        state.CoveredUntil = horizon;
        state.Baselined = true;
        return toasts;
    }

    /// <summary>
    /// Every half minute: a reminder before each lesson, and a warning when a deadline is less
    /// than 24 hours away. Each is shown once.
    /// </summary>
    public static List<Toast> PlanReminders(IReadOnlyList<CalendarEvent> events, Settings settings, NotificationState state, DateTimeOffset now, TimeZoneInfo zone)
    {
        var toasts = new List<Toast>();
        var lead = TimeSpan.FromMinutes(settings.ReminderMinutes);

        foreach (var lesson in events.Where(e => e.IsLesson && e.Start > now && e.Start - now <= lead).OrderBy(e => e.Start))
        {
            var key = $"{lesson.Uid}|{lesson.Start.UtcTicks}";
            if (state.Reminded.ContainsKey(key)) continue;
            state.Reminded[key] = lesson.Start;
            if (!settings.NotifyLessons) continue;
            toasts.Add(new Toast(
                $"{Format.Capitalize(Format.Until(lesson.Start, now))}: {lesson.Title}",
                Format.Join(Format.Range(lesson.Start, lesson.End, zone), lesson.Location ?? "intet lokale angivet", lesson.Course)));
        }

        foreach (var deadline in events.Where(e => e.IsDeadline && e.Start > now && e.Start - now <= Schedule.UrgentDeadline).OrderBy(e => e.Start))
        {
            var key = $"{deadline.Uid}|{deadline.Start.UtcTicks}";
            if (state.DeadlineWarned.ContainsKey(key)) continue;
            state.DeadlineWarned[key] = deadline.Start;
            if (!settings.NotifyDeadlines) continue;
            toasts.Add(new Toast(
                $"Deadline {Format.DayAndClock(deadline.Start, now, zone)}",
                Format.Join(deadline.Title, deadline.Course)));
        }

        Prune(state.Reminded, now);
        Prune(state.DeadlineWarned, now);
        return toasts;
    }

    private static void Prune(Dictionary<string, DateTimeOffset> seen, DateTimeOffset now)
    {
        foreach (var key in seen.Where(kv => kv.Value < now.AddDays(-2)).Select(kv => kv.Key).ToList()) seen.Remove(key);
    }

    private static string Clean(string? location) => (location ?? "").Trim();
}
