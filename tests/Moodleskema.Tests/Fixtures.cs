using System.Globalization;
using Moodleskema.Core;

namespace Moodleskema.Tests;

/// <summary>Test data. All times are Danish local time in December 2026 (UTC+1) unless a test says otherwise.</summary>
public static class Fixtures
{
    public static readonly TimeZoneInfo Cph =
        ICal.FindZone("Europe/Copenhagen") ?? ICal.FindZone("Romance Standard Time") ?? throw new InvalidOperationException("Ingen dansk tidszone");

    /// <summary>"2026-12-14 10:15" as Danish local time.</summary>
    public static DateTimeOffset At(string local)
    {
        var time = DateTime.ParseExact(local, "yyyy'-'MM'-'dd' 'HH':'mm", CultureInfo.InvariantCulture);
        return new DateTimeOffset(time, Cph.GetUtcOffset(time));
    }

    public static CalendarEvent Lesson(string uid, string title, string start, string end, string? room = null, string? course = null) =>
        new(uid, title, At(start), At(end), EventKind.Lesson, course, room);

    public static CalendarEvent Deadline(string uid, string title, string due, string? course = null) =>
        new(uid, title, At(due), At(due), EventKind.Deadline, course);

    public static string Calendar(params string[] events) =>
        "BEGIN:VCALENDAR\r\n" +
        "METHOD:PUBLISH\r\n" +
        "PRODID:-//Moodle Pty Ltd//NONSGML Moodle Version 2024100700//EN\r\n" +
        "VERSION:2.0\r\n" +
        string.Concat(events) +
        "END:VCALENDAR\r\n";

    /// <summary>One VEVENT. <paramref name="lines"/> are the property lines, without CRLF.</summary>
    public static string Event(params string[] lines) =>
        "BEGIN:VEVENT\r\n" + string.Concat(lines.Select(l => l + "\r\n")) + "END:VEVENT\r\n";

    /// <summary>
    /// Monday 14/12-2026: three lessons and a deadline at 23:59. Tuesday 15/12: one lesson.
    /// Thursday 17/12: one lesson. Deadlines Friday 18/12 12:00 and Tuesday 22/12 12:00.
    /// </summary>
    public static List<CalendarEvent> Week(bool withMondayDeadline = true)
    {
        var events = new List<CalendarEvent>
        {
            Lesson("l1", "SU forelæsning", "2026-12-14 08:15", "2026-12-14 10:00", "0.1.95", "SU"),
            Lesson("l2", "OOP forelæsning", "2026-12-14 10:15", "2026-12-14 12:00", "0.2.13", "OOP"),
            Lesson("l3", "OOP øvelser", "2026-12-14 12:30", "2026-12-14 14:15", "Grupperum 4.112", "OOP"),
            Lesson("l4", "DSA forelæsning", "2026-12-15 09:00", "2026-12-15 11:00", "0.1.95", "DSA"),
            Lesson("l5", "SU workshop", "2026-12-17 12:30", "2026-12-17 16:15", "Auditorium 1", "SU"),
            Deadline("d2", "Miniprojekt", "2026-12-18 12:00", "SU"),
            Deadline("d3", "Rapportudkast", "2026-12-22 12:00", "P3"),
        };
        if (withMondayDeadline) events.Add(Deadline("d1", "Aflevering 3", "2026-12-14 23:59", "OOP"));
        return events.OrderBy(e => e.Start).ToList();
    }

    public static Settings TestSettings(int reminderMinutes = 15) => new()
    {
        CalendarUrl = "https://www.moodle.aau.dk/calendar/export_execute.php?userid=1&authtoken=hemmelig&preset_what=all&preset_time=recentupcoming",
        ReminderMinutes = reminderMinutes,
    };
}
