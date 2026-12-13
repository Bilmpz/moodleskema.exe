using Moodleskema.Core;
using static Moodleskema.Tests.Fixtures;

namespace Moodleskema.Tests;

public class LogicTests
{
    [Fact]
    public void During_a_lesson_the_icon_says_now()
    {
        var events = Week();
        var now = At("2026-12-14 10:30");

        var status = Schedule.Status(events, now, Cph, 15);

        Assert.Equal(IconStatus.Now, status);
        Assert.Equal("nu", Schedule.IconText(status, events, now, Cph));
        Assert.Equal("l2", Schedule.Current(events, now)!.Uid);
        Assert.Equal("l3", Schedule.Next(events, now)!.Uid);
    }

    [Fact]
    public void Shortly_before_a_lesson_the_icon_shows_its_hour()
    {
        var events = Week();
        var now = At("2026-12-14 12:20");

        var status = Schedule.Status(events, now, Cph, 15);

        Assert.Equal(IconStatus.Soon, status);
        Assert.Equal("12", Schedule.IconText(status, events, now, Cph));
    }

    [Fact]
    public void A_deadline_within_a_day_beats_a_later_lesson_but_not_one_about_to_start()
    {
        var events = Week();

        Assert.Equal(IconStatus.Deadline, Schedule.Status(events, At("2026-12-14 12:05"), Cph, 15));
        Assert.Equal("!", Schedule.IconText(IconStatus.Deadline, events, At("2026-12-14 12:05"), Cph));
        Assert.Equal(IconStatus.Soon, Schedule.Status(events, At("2026-12-14 12:16"), Cph, 15));
    }

    [Fact]
    public void Later_today_and_free_for_the_day()
    {
        var events = Week(withMondayDeadline: false);

        var morning = Schedule.Status(events, At("2026-12-14 07:00"), Cph, 15);
        Assert.Equal(IconStatus.Today, morning);
        Assert.Equal("8", Schedule.IconText(morning, events, At("2026-12-14 07:00"), Cph));

        var afternoon = Schedule.Status(events, At("2026-12-14 15:00"), Cph, 15);
        Assert.Equal(IconStatus.Free, afternoon);
        Assert.Equal("–", Schedule.IconText(afternoon, events, At("2026-12-14 15:00"), Cph));
    }

    [Fact]
    public void A_longer_reminder_time_widens_soon()
    {
        var events = Week(withMondayDeadline: false);

        Assert.Equal(IconStatus.Today, Schedule.Status(events, At("2026-12-14 07:50"), Cph, 15));
        Assert.Equal(IconStatus.Soon, Schedule.Status(events, At("2026-12-14 07:50"), Cph, 30));
    }

    [Fact]
    public void Lists_the_day_the_next_teaching_day_and_the_coming_deadlines()
    {
        var events = Week();

        var monday = Schedule.OnDay(events, new DateTime(2026, 12, 14), Cph);
        Assert.Equal(new[] { "l1", "l2", "l3" }, monday.Select(e => e.Uid));

        Assert.Equal(new DateTime(2026, 12, 15), Schedule.NextTeachingDay(events, At("2026-12-14 10:00"), Cph));
        Assert.Equal(new DateTime(2026, 12, 17), Schedule.NextTeachingDay(events, At("2026-12-15 12:00"), Cph));
        Assert.Null(Schedule.NextTeachingDay(events, At("2026-12-17 18:00"), Cph));

        var deadlines = Schedule.Deadlines(events, At("2026-12-14 10:00"), 7);
        Assert.Equal(new[] { "d1", "d2" }, deadlines.Select(e => e.Uid));
    }

    [Fact]
    public void Writes_days_in_danish()
    {
        var now = At("2026-12-14 10:00");

        Assert.Equal("i dag", Format.Day(At("2026-12-14 23:59"), now, Cph));
        Assert.Equal("i morgen", Format.Day(At("2026-12-15 00:00"), now, Cph));
        Assert.Equal("tor 17/12", Format.Day(At("2026-12-17 12:30"), now, Cph));
        Assert.Equal("i morgen 09:00", Format.DayAndClock(At("2026-12-15 09:00"), now, Cph));
    }

    [Theory]
    [InlineData(0.5, "1 min")]
    [InlineData(25, "25 min")]
    [InlineData(59.2, "1 t")]
    [InlineData(125, "2 t 5 min")]
    [InlineData(600, "10 t")]
    [InlineData(4320, "3 dage")]
    public void Writes_durations(double minutes, string expected)
    {
        Assert.Equal(expected, Format.Duration(TimeSpan.FromMinutes(minutes)));
    }

    [Fact]
    public void Counts_down_and_says_now()
    {
        var now = At("2026-12-14 10:02");

        Assert.Equal("om 13 min", Format.Until(At("2026-12-14 10:15"), now));
        Assert.Equal("nu", Format.Until(At("2026-12-14 10:00"), now));
    }

    [Fact]
    public void Cleans_the_calendar_link_and_never_shows_its_token()
    {
        Assert.True(CalendarLink.TryNormalize(" webcal://www.moodle.aau.dk/calendar/export_execute.php?userid=1&authtoken=abc ", out var url));
        Assert.Equal("https://www.moodle.aau.dk/calendar/export_execute.php?userid=1&authtoken=abc", url);
        Assert.False(CalendarLink.TryNormalize("http://www.moodle.aau.dk/calendar/export_execute.php", out _));
        Assert.False(CalendarLink.TryNormalize("moodle.aau.dk", out _));
        Assert.False(CalendarLink.TryNormalize("", out _));

        Assert.Equal("https://www.moodle.aau.dk/calendar/export_execute.php?…", CalendarLink.Mask(url));
        Assert.Equal("https://www.moodle.aau.dk/calendar/view.php?view=upcoming", CalendarLink.MoodleCalendarPage(url));
        Assert.Null(CalendarLink.MoodleCalendarPage("https://example.com/skema.ics"));
    }
}
