using Moodleskema.Core;
using Xunit.Abstractions;

namespace Moodleskema.Tests;

/// <summary>
/// A real fetch of your own Moodle calendar. Not part of the normal run, and it needs the link:
/// $env:MOODLESKEMA_ICS_URL = "https://…"; dotnet test --filter "Category=Live"
/// The link is never printed.
/// </summary>
[Trait("Category", "Live")]
public class LiveTests
{
    private readonly ITestOutputHelper output;

    public LiveTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public async Task Fetches_the_real_moodle_calendar()
    {
        var url = Environment.GetEnvironmentVariable("MOODLESKEMA_ICS_URL") ?? "";
        if (!CalendarLink.TryNormalize(url, out url))
        {
            output.WriteLine("SPRUNGET: MOODLESKEMA_ICS_URL er ikke sat.");
            return;
        }

        var zone = TimeZoneInfo.Local;
        var now = DateTimeOffset.Now;
        var service = new ScheduleService(new HttpTextFetcher().GetAsync);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var snapshot = await service.GetSnapshotAsync(new Settings { CalendarUrl = url }, now, zone, cancel.Token);
        var events = snapshot.Events;

        var lessons = events.Where(e => e.IsLesson).ToList();
        output.WriteLine($"Kilde: {CalendarLink.Mask(url)}");
        output.WriteLine($"Begivenheder: {events.Count} · timer {lessons.Count} (med lokale {lessons.Count(e => e.Location is not null)}, med kursus {lessons.Count(e => e.Course is not null)}) · deadlines {events.Count(e => e.IsDeadline)} · hele dage {events.Count(e => e.Kind == EventKind.AllDay)}");
        if (events.Count > 0) output.WriteLine($"Periode: {Format.DayAndClock(events[0].Start, now, zone)} til {Format.DayAndClock(events[^1].Start, now, zone)}");

        output.WriteLine("Næste timer:");
        foreach (var lesson in lessons.Where(e => e.End > now).Take(5))
        {
            output.WriteLine($"  {Format.Day(lesson.Start, now, zone)} {Format.Range(lesson.Start, lesson.End, zone)} · {lesson.Title} · lokale: {lesson.Location ?? "MANGLER"} · kursus: {lesson.Course ?? "MANGLER"}");
        }
        output.WriteLine("Næste deadlines:");
        foreach (var deadline in Schedule.Deadlines(events, now, 30).Take(5))
        {
            output.WriteLine($"  {Format.DayAndClock(deadline.Start, now, zone)} · {deadline.Title} · kursus: {deadline.Course ?? "MANGLER"}");
        }
        var sample = lessons.FirstOrDefault(e => e.Location is null && e.Description is not null);
        if (sample is not null)
        {
            output.WriteLine($"Eksempel på beskrivelse uden lokale ({sample.Title}):");
            output.WriteLine("  " + Format.Truncate(sample.Description!.Replace("\n", " ⏎ "), 300));
        }
        output.WriteLine($"Ikon nu: {Schedule.IconText(Schedule.Status(events, now, zone, 15), events, now, zone)} ({Schedule.Status(events, now, zone, 15)})");

        Assert.NotEmpty(events);
        Assert.All(lessons, e => Assert.True(e.End > e.Start));
        Assert.All(events, e => Assert.InRange(e.Start, now.AddDays(-30), now.AddDays(400)));
    }
}
