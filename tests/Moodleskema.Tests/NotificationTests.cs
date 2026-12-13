using Moodleskema.Core;
using static Moodleskema.Tests.Fixtures;

namespace Moodleskema.Tests;

public class NotificationTests
{
    private static List<CalendarEvent> Before() => new()
    {
        Lesson("l2", "OOP forelæsning", "2026-12-14 10:15", "2026-12-14 12:00", "0.2.13", "OOP"),
        Lesson("l3", "OOP øvelser", "2026-12-14 12:30", "2026-12-14 14:15", "Grupperum 4.112", "OOP"),
        Lesson("l4", "DSA forelæsning", "2026-12-15 09:00", "2026-12-15 11:00", "0.1.95", "DSA"),
        Lesson("l5", "SU workshop", "2026-12-17 12:30", "2026-12-17 16:15", "Auditorium 1", "SU"),
    };

    [Fact]
    public void The_first_calendar_is_the_starting_point_not_news()
    {
        var state = new NotificationState();

        var toasts = NotificationPlanner.PlanChanges(Before(), TestSettings(), state, At("2026-12-14 07:00"), Cph);

        Assert.Empty(toasts);
        Assert.True(state.Baselined);
        Assert.Equal(4, state.Known.Count);
    }

    [Fact]
    public void Announces_moved_new_changed_room_and_cancelled_lessons()
    {
        var state = new NotificationState();
        NotificationPlanner.PlanChanges(Before(), TestSettings(), state, At("2026-12-14 07:00"), Cph);

        var after = new List<CalendarEvent>
        {
            Lesson("l2", "OOP forelæsning", "2026-12-14 10:30", "2026-12-14 12:15", "0.2.13", "OOP"),
            Lesson("l3", "OOP øvelser", "2026-12-14 12:30", "2026-12-14 14:15", "Grupperum 4.115", "OOP"),
            Lesson("l5", "SU workshop", "2026-12-17 12:30", "2026-12-17 16:15", "Auditorium 1", "SU"),
            Lesson("l6", "DSA øvelser", "2026-12-16 10:00", "2026-12-16 12:00", "0.1.95", "DSA"),
            Deadline("d9", "Aflevering 4", "2026-12-20 23:59", "OOP"),
        };
        var toasts = NotificationPlanner.PlanChanges(after, TestSettings(), state, At("2026-12-14 07:30"), Cph);

        Assert.Equal(new[] { "Undervisning flyttet", "Nyt lokale", "Ny undervisning", "Ny deadline", "Undervisning aflyst" }, toasts.Select(t => t.Title));
        Assert.Equal("OOP forelæsning · i dag 10:30–12:15 · før i dag 10:15", toasts[0].Text);
        Assert.Equal("OOP øvelser · i dag 12:30 · nu Grupperum 4.115", toasts[1].Text);
        Assert.Equal("DSA øvelser · ons 16/12 10:00 · 0.1.95", toasts[2].Text);
        Assert.Equal("Aflevering 4 · OOP · søn 20/12 23:59", toasts[3].Text);
        Assert.Equal("DSA forelæsning · i morgen 09:00 · 0.1.95", toasts[4].Text);
    }

    [Fact]
    public void An_empty_answer_is_not_a_mass_cancellation()
    {
        var state = new NotificationState();
        NotificationPlanner.PlanChanges(Before(), TestSettings(), state, At("2026-12-14 07:00"), Cph);

        var toasts = NotificationPlanner.PlanChanges(new List<CalendarEvent>(), TestSettings(), state, At("2026-12-14 07:15"), Cph);

        Assert.Empty(toasts);
        Assert.Equal(4, state.Known.Count);
    }

    [Fact]
    public void A_lesson_that_comes_into_view_is_not_new_but_one_added_inside_the_period_is()
    {
        var state = new NotificationState();
        NotificationPlanner.PlanChanges(new List<CalendarEvent>(), TestSettings(), state, At("2026-12-01 08:00"), Cph);

        var later = new List<CalendarEvent>
        {
            Lesson("far", "Langt ude", "2026-12-16 10:00", "2026-12-16 12:00"),
            Lesson("near", "Ny time", "2026-12-08 10:00", "2026-12-08 12:00"),
        };
        var toasts = NotificationPlanner.PlanChanges(later, TestSettings(), state, At("2026-12-04 08:00"), Cph);

        var toast = Assert.Single(toasts);
        Assert.Equal("Ny undervisning", toast.Title);
        Assert.StartsWith("Ny time", toast.Text);
        Assert.True(state.Known.ContainsKey("far"));
    }

    [Fact]
    public void Reminds_once_before_each_lesson()
    {
        var state = new NotificationState();
        var events = Week();

        var first = NotificationPlanner.PlanReminders(events, TestSettings(), state, At("2026-12-14 10:02"), Cph);
        var again = NotificationPlanner.PlanReminders(events, TestSettings(), state, At("2026-12-14 10:03"), Cph);

        var toast = Assert.Single(first.Where(t => !t.Title.StartsWith("Deadline")));
        Assert.Equal("Om 13 min: OOP forelæsning", toast.Title);
        Assert.Equal("10:15–12:00 · 0.2.13 · OOP", toast.Text);
        Assert.Empty(again);
    }

    [Fact]
    public void Warns_once_when_a_deadline_is_less_than_a_day_away()
    {
        var state = new NotificationState();
        var events = Week();

        var first = NotificationPlanner.PlanReminders(events, TestSettings(), state, At("2026-12-14 07:00"), Cph);
        var again = NotificationPlanner.PlanReminders(events, TestSettings(), state, At("2026-12-14 07:30"), Cph);

        var toast = Assert.Single(first);
        Assert.Equal("Deadline i dag 23:59", toast.Title);
        Assert.Equal("Aflevering 3 · OOP", toast.Text);
        Assert.Empty(again);
    }

    [Fact]
    public void Switched_off_messages_are_remembered_but_not_shown_and_old_keys_are_dropped()
    {
        var state = new NotificationState();
        state.Reminded["gammel|1"] = At("2026-12-01 10:00");
        var quiet = TestSettings() with { NotifyLessons = false, NotifyDeadlines = false };

        var toasts = NotificationPlanner.PlanReminders(Week(), quiet, state, At("2026-12-14 10:02"), Cph);

        Assert.Empty(toasts);
        Assert.Contains(state.Reminded.Keys, k => k.StartsWith("l2|"));
        Assert.Contains(state.DeadlineWarned.Keys, k => k.StartsWith("d1|"));
        Assert.DoesNotContain("gammel|1", state.Reminded.Keys);
    }
}
