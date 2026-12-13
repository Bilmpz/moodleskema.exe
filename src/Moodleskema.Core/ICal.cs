using System.Globalization;
using System.Text;

namespace Moodleskema.Core;

/// <summary>
/// Reads the iCalendar (.ics) file Moodle exports. Only what a timetable needs: VEVENT with
/// UID, SUMMARY, DTSTART, DTEND or DURATION, LOCATION, CATEGORIES, DESCRIPTION and STATUS.
/// Moodle writes every occurrence as its own event, so RRULE is not expanded.
/// </summary>
public static class ICal
{
    private static readonly string[] LocationLabels = { "lokale", "lokation", "sted", "rum", "room", "location" };

    public static bool LooksLikeCalendar(string text) =>
        text.TrimStart('﻿', ' ', '\r', '\n', '\t').StartsWith("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase);

    public static List<CalendarEvent> Parse(string text, TimeZoneInfo zone)
    {
        var events = new List<CalendarEvent>();
        Dictionary<string, (string Value, Dictionary<string, string> Params)>? current = null;
        var categories = new List<string>();

        foreach (var line in Unfold(text))
        {
            if (line.Length == 0) continue;
            var (name, parameters, value) = Split(line);
            if (name == "BEGIN" && value.Equals("VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                current = new Dictionary<string, (string, Dictionary<string, string>)>();
                categories = new List<string>();
                continue;
            }
            if (current is null) continue;
            if (name == "END" && value.Equals("VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                if (Build(current, categories, zone) is { } built) events.Add(built);
                current = null;
                continue;
            }
            if (name == "CATEGORIES")
            {
                categories.AddRange(SplitList(value));
                continue;
            }
            // First value wins; Moodle never repeats these.
            current.TryAdd(name, (value, parameters));
        }

        return events.OrderBy(e => e.Start).ThenBy(e => e.Title, StringComparer.CurrentCulture).ToList();
    }

    private static CalendarEvent? Build(
        Dictionary<string, (string Value, Dictionary<string, string> Params)> props,
        List<string> categories,
        TimeZoneInfo zone)
    {
        if (!props.TryGetValue("DTSTART", out var startProp)) return null;
        if (props.TryGetValue("STATUS", out var status) && status.Value.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase)) return null;
        if (ParseDateTime(startProp.Value, startProp.Params, zone) is not { } startInfo) return null;

        var start = startInfo.Value;
        var allDay = startInfo.DateOnly;
        DateTimeOffset end;
        if (props.TryGetValue("DTEND", out var endProp) && ParseDateTime(endProp.Value, endProp.Params, zone) is { } endInfo)
        {
            end = endInfo.Value;
        }
        else if (props.TryGetValue("DURATION", out var duration) && ParseDuration(duration.Value) is TimeSpan length)
        {
            end = start + length;
        }
        else
        {
            end = allDay ? start.AddDays(1) : start;
        }
        if (end < start) end = start;

        var title = props.TryGetValue("SUMMARY", out var summary) ? Unescape(summary.Value).Trim() : "";
        if (title.Length == 0) title = "(uden titel)";
        var description = props.TryGetValue("DESCRIPTION", out var desc) ? Unescape(desc.Value).Trim() : null;
        var location = props.TryGetValue("LOCATION", out var loc) ? Unescape(loc.Value).Trim() : null;
        if (string.IsNullOrWhiteSpace(location)) location = LocationFromDescription(description);
        var course = categories.Select(c => c.Trim()).FirstOrDefault(c => c.Length > 0);

        var kind = allDay ? EventKind.AllDay : end == start ? EventKind.Deadline : EventKind.Lesson;
        var uid = props.TryGetValue("UID", out var uidProp) && uidProp.Value.Trim().Length > 0
            ? uidProp.Value.Trim()
            : $"{title}|{start.UtcTicks}";

        return new CalendarEvent(uid, title, start, end, kind, course, string.IsNullOrWhiteSpace(location) ? null : location,
            string.IsNullOrWhiteSpace(description) ? null : description);
    }

    /// <summary>Finds a line such as "Lokale: 0.2.13" in the description, for calendars that leave LOCATION empty.</summary>
    public static string? LocationFromDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return null;
        foreach (var raw in description.Split('\n'))
        {
            var line = raw.Trim();
            var colon = line.IndexOf(':');
            if (colon <= 0) continue;
            var label = line[..colon].Trim().ToLowerInvariant();
            if (!LocationLabels.Contains(label)) continue;
            var value = line[(colon + 1)..].Trim();
            if (value.Length > 0) return value;
        }
        return null;
    }

    /// <summary>Joins folded lines: a line that starts with a space or tab continues the one before.</summary>
    public static IEnumerable<string> Unfold(string text)
    {
        var builder = new StringBuilder();
        var started = false;
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (raw.Length > 0 && (raw[0] == ' ' || raw[0] == '\t'))
            {
                builder.Append(raw, 1, raw.Length - 1);
                continue;
            }
            if (started) yield return builder.ToString();
            builder.Clear();
            builder.Append(raw);
            started = true;
        }
        if (started) yield return builder.ToString();
    }

    /// <summary>NAME;PARAM=a;PARAM2="b:c":VALUE → (NAME, params, VALUE). A colon inside quotes is not the separator.</summary>
    public static (string Name, Dictionary<string, string> Params, string Value) Split(string line)
    {
        var inQuotes = false;
        var colon = -1;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') inQuotes = !inQuotes;
            else if (line[i] == ':' && !inQuotes)
            {
                colon = i;
                break;
            }
        }
        var head = colon < 0 ? line : line[..colon];
        var value = colon < 0 ? "" : line[(colon + 1)..];

        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var parts = head.Split(';');
        for (var i = 1; i < parts.Length; i++)
        {
            var eq = parts[i].IndexOf('=');
            if (eq <= 0) continue;
            parameters[parts[i][..eq].Trim()] = parts[i][(eq + 1)..].Trim().Trim('"');
        }
        return (parts[0].Trim().ToUpperInvariant(), parameters, value);
    }

    public static string Unescape(string value)
    {
        var builder = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '\\' && i + 1 < value.Length)
            {
                var next = value[++i];
                builder.Append(next switch
                {
                    'n' or 'N' => '\n',
                    _ => next,
                });
                continue;
            }
            builder.Append(value[i]);
        }
        return builder.ToString();
    }

    private static IEnumerable<string> SplitList(string value)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '\\' && i + 1 < value.Length)
            {
                builder.Append(value[i]).Append(value[++i]);
                continue;
            }
            if (value[i] == ',')
            {
                yield return Unescape(builder.ToString());
                builder.Clear();
                continue;
            }
            builder.Append(value[i]);
        }
        yield return Unescape(builder.ToString());
    }

    /// <summary>
    /// 20261214T091500Z (UTC), 20261214T101500 with TZID, 20261214T101500 floating (read in <paramref name="zone"/>),
    /// or 20261214 (a date, VALUE=DATE).
    /// </summary>
    public static (DateTimeOffset Value, bool DateOnly)? ParseDateTime(string raw, IReadOnlyDictionary<string, string> parameters, TimeZoneInfo zone)
    {
        var value = raw.Trim();
        var dateOnly = value.Length == 8 || (parameters.TryGetValue("VALUE", out var type) && type.Equals("DATE", StringComparison.OrdinalIgnoreCase));
        if (dateOnly)
        {
            if (value.Length < 8 || !DateTime.TryParseExact(value[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return null;
            return (Local(day, zone), true);
        }

        var utc = value.EndsWith('Z') || value.EndsWith('z');
        var text = utc ? value[..^1] : value;
        if (!DateTime.TryParseExact(text, new[] { "yyyyMMdd'T'HHmmss", "yyyyMMdd'T'HHmm" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) return null;

        if (utc) return (new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Utc)), false);
        var eventZone = parameters.TryGetValue("TZID", out var tzid) ? FindZone(tzid) ?? zone : zone;
        return (Local(time, eventZone), false);
    }

    private static DateTimeOffset Local(DateTime time, TimeZoneInfo zone)
    {
        var unspecified = DateTime.SpecifyKind(time, DateTimeKind.Unspecified);
        // A time that does not exist (the hour skipped in spring) is moved one hour on.
        if (zone.IsInvalidTime(unspecified)) unspecified = unspecified.AddHours(1);
        return new DateTimeOffset(unspecified, zone.GetUtcOffset(unspecified));
    }

    /// <summary>Looks up a TZID such as "Europe/Copenhagen" or "Romance Standard Time". Null if unknown.</summary>
    public static TimeZoneInfo? FindZone(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id.Trim());
        }
        catch (Exception error) when (error is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>ISO 8601 durations as used in iCalendar: PT1H45M, P1D, P1W, -PT15M.</summary>
    public static TimeSpan? ParseDuration(string raw)
    {
        var value = raw.Trim().ToUpperInvariant();
        var negative = value.StartsWith('-');
        value = value.TrimStart('+', '-');
        if (!value.StartsWith('P')) return null;
        var total = TimeSpan.Zero;
        var number = 0;
        var hasNumber = false;
        var inTime = false;
        foreach (var c in value[1..])
        {
            if (char.IsDigit(c))
            {
                number = number * 10 + (c - '0');
                hasNumber = true;
                continue;
            }
            if (c == 'T')
            {
                inTime = true;
                continue;
            }
            if (!hasNumber) return null;
            total += (c, inTime) switch
            {
                ('W', false) => TimeSpan.FromDays(7 * number),
                ('D', false) => TimeSpan.FromDays(number),
                ('H', true) => TimeSpan.FromHours(number),
                ('M', true) => TimeSpan.FromMinutes(number),
                ('S', true) => TimeSpan.FromSeconds(number),
                _ => TimeSpan.Zero,
            };
            number = 0;
            hasNumber = false;
        }
        return negative ? -total : total;
    }
}
