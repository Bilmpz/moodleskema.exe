using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Moodleskema.Core;

namespace Moodleskema;

/// <summary>The panel that opens above the icon, in the style of Windows 11's own flyouts.</summary>
public partial class FlyoutWindow : Window
{
    private const int MaxRows = 6;

    public FlyoutWindow()
    {
        InitializeComponent();
        Deactivated += (_, _) => HideFlyout();
        KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape) HideFlyout();
        };
    }

    public event EventHandler? RefreshRequested;
    public event EventHandler? SettingsRequested;
    public event EventHandler? MoodleRequested;

    /// <summary>When the flyout last closed, so a click on the icon that closed it does not reopen it.</summary>
    public DateTime HiddenAt { get; private set; } = DateTime.MinValue;

    private void HideFlyout()
    {
        if (!IsVisible) return;
        Hide();
        HiddenAt = DateTime.UtcNow;
    }

    /// <summary>Opens in the bottom-right corner of the work area, just above the taskbar.</summary>
    public void ShowNearTray()
    {
        var area = SystemParameters.WorkArea;
        Opacity = 0;
        Left = area.Right - Width;
        Top = area.Bottom - 200;
        Show();
        UpdateLayout();
        Left = area.Right - ActualWidth;
        Top = area.Bottom - ActualHeight;
        Opacity = 1;
        Activate();
    }

    private void OnRefreshClick(object sender, RoutedEventArgs e) => RefreshRequested?.Invoke(this, EventArgs.Empty);

    private void OnSettingsClick(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke(this, EventArgs.Empty);

    private void OnMoodleClick(object sender, RoutedEventArgs e) => MoodleRequested?.Invoke(this, EventArgs.Empty);

    private Brush Resource(string key) => (Brush)FindResource(key);

    public void Render(Snapshot? snapshot, Settings settings, string? error, bool refreshing, DateTimeOffset now)
    {
        var zone = TimeZoneInfo.Local;
        var dark = Theme.IsDark();
        DateText.Text = Format.Capitalize(Format.LongDay(now, zone));
        MoodleButton.Visibility = CalendarLink.MoodleCalendarPage(settings.CalendarUrl) is null ? Visibility.Collapsed : Visibility.Visible;

        if (!settings.HasCalendar)
        {
            Theme.ApplyStatus(Resources, IconStatus.Setup, dark);
            ShowSetup();
            FooterText.Text = "";
            return;
        }
        SetupButton.Visibility = Visibility.Collapsed;

        if (snapshot is null)
        {
            Theme.ApplyStatus(Resources, IconStatus.Unknown, dark);
            HeroLabel.Text = refreshing ? "HENTER" : "INGEN DATA";
            HeroTitle.Text = refreshing ? "Henter dit skema …" : "Skemaet kunne ikke hentes";
            HeroCourse.Text = error ?? "";
            HeroCourse.TextTrimming = TextTrimming.None;
            HeroCourse.TextWrapping = TextWrapping.Wrap;
            HeroCourse.Visibility = Visibility.Visible;
            HeroDetails.Visibility = Visibility.Collapsed;
            Progress.Visibility = Visibility.Collapsed;
            HeroAfter.Text = "";
            Sections.Visibility = Visibility.Collapsed;
            FooterText.Text = "";
            return;
        }

        var events = snapshot.Events;
        var status = Schedule.Status(events, now, zone, settings.ReminderMinutes);
        Theme.ApplyStatus(Resources, status, dark);
        RenderHero(events, now, zone);

        Sections.Visibility = Visibility.Visible;
        var today = Format.LocalDate(now, zone);
        RenderDay(TodayPanel, Schedule.OnDay(events, today, zone), now, zone, "Ingen undervisning resten af dagen.", isToday: true);

        var nextDay = Schedule.NextTeachingDay(events, now, zone);
        if (nextDay is DateTime day)
        {
            var dayStart = new DateTimeOffset(day, zone.GetUtcOffset(day));
            NextDayTitle.Text = day == today.AddDays(1) ? "I morgen" : $"Næste undervisning: {Format.Day(dayStart, now, zone)}";
            RenderDay(NextDayPanel, Schedule.OnDay(events, day, zone), now, zone, "", isToday: false);
        }
        else
        {
            NextDayTitle.Text = "Senere";
            NextDayPanel.Children.Clear();
            NextDayPanel.Children.Add(TextLine("Ingen undervisning i kalenderen.", secondary: true));
        }

        RenderDeadlines(Schedule.Deadlines(events, now, settings.DeadlineDays), settings.DeadlineDays, now, zone, dark);

        var updated = refreshing ? "Opdaterer …" : $"Opdateret {Format.Clock(snapshot.FetchedAt, zone)}";
        FooterText.Text = error is null ? updated : $"{updated} · {error}";
        FooterText.ToolTip = error;
    }

    private void ShowSetup()
    {
        HeroLabel.Text = "KOM I GANG";
        HeroTitle.Text = "Forbind dit Moodle-skema";
        HeroCourse.Text = "Så viser Moodleskema din undervisning, dine lokaler og dine deadlines. Linket finder du i Moodle:";
        HeroCourse.TextTrimming = TextTrimming.None;
        HeroCourse.TextWrapping = TextWrapping.Wrap;
        HeroCourse.Visibility = Visibility.Visible;
        HeroDetails.Visibility = Visibility.Collapsed;
        Progress.Visibility = Visibility.Collapsed;
        HeroAfter.Text = "Moodle → Kalender → Importér eller eksportér kalendere → Eksportér kalender → Hent kalender-URL.";
        HeroAfter.TextWrapping = TextWrapping.Wrap;
        HeroAfter.TextTrimming = TextTrimming.None;
        SetupButton.Visibility = Visibility.Visible;
        Sections.Visibility = Visibility.Collapsed;
    }

    private void RenderHero(IReadOnlyList<CalendarEvent> events, DateTimeOffset now, TimeZoneInfo zone)
    {
        HeroCourse.TextTrimming = TextTrimming.CharacterEllipsis;
        HeroCourse.TextWrapping = TextWrapping.NoWrap;
        HeroAfter.TextWrapping = TextWrapping.NoWrap;
        HeroAfter.TextTrimming = TextTrimming.CharacterEllipsis;

        var current = Schedule.Current(events, now);
        var next = Schedule.Next(events, now);
        var shown = current ?? next;

        if (shown is null)
        {
            HeroLabel.Text = "FRI";
            HeroTitle.Text = "Ingen undervisning forude";
            HeroCourse.Text = "Kalenderen har ingen flere timer.";
            HeroCourse.Visibility = Visibility.Visible;
            HeroDetails.Visibility = Visibility.Collapsed;
            Progress.Visibility = Visibility.Collapsed;
            HeroAfter.Text = "";
            return;
        }

        if (current is not null)
        {
            HeroLabel.Text = $"NU · SLUTTER {Format.Until(current.End, now).ToUpper(Format.Danish)}";
            var total = (current.End - current.Start).TotalSeconds;
            var done = total <= 0 ? 1 : Math.Clamp((now - current.Start).TotalSeconds / total, 0, 1);
            ProgressDone.Width = new GridLength(done, GridUnitType.Star);
            ProgressRest.Width = new GridLength(1 - done, GridUnitType.Star);
            Progress.Visibility = Visibility.Visible;
            HeroAfter.Text = next is null ? "" : $"Derefter: {Format.Join($"{Format.Day(next.Start, now, zone)} {Format.Clock(next.Start, zone)}", next.Title, next.Location)}";
        }
        else
        {
            var day = Format.Day(next!.Start, now, zone);
            var when = day == "i dag" ? Format.Until(next.Start, now) : day;
            HeroLabel.Text = $"NÆSTE · {when.ToUpper(Format.Danish)}";
            Progress.Visibility = Visibility.Collapsed;
            HeroAfter.Text = "";
        }

        HeroTitle.Text = shown.Title;
        HeroCourse.Text = shown.Course ?? "";
        HeroCourse.Visibility = string.IsNullOrEmpty(shown.Course) ? Visibility.Collapsed : Visibility.Visible;
        HeroDetails.Visibility = Visibility.Visible;
        HeroTime.Text = Format.Range(shown.Start, shown.End, zone);
        HeroRoom.Text = shown.Location ?? "Intet lokale angivet";
        HeroRoomChip.ToolTip = shown.Location;
    }

    private void RenderDay(StackPanel panel, List<CalendarEvent> items, DateTimeOffset now, TimeZoneInfo zone, string empty, bool isToday)
    {
        panel.Children.Clear();
        var visible = isToday ? items.Where(e => e.Kind == EventKind.AllDay || e.End > now).ToList() : items;
        if (isToday && visible.Count == 0)
        {
            panel.Children.Add(TextLine(items.Count == 0 ? "Ingen undervisning i dag." : empty, secondary: true));
            return;
        }
        foreach (var item in visible.Take(MaxRows)) panel.Children.Add(LessonRow(item, now, zone));
        if (visible.Count > MaxRows) panel.Children.Add(TextLine($"+{visible.Count - MaxRows} flere", secondary: true));
    }

    private UIElement LessonRow(CalendarEvent item, DateTimeOffset now, TimeZoneInfo zone)
    {
        var ongoing = item.IsLesson && item.Start <= now && item.End > now;
        var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var time = new TextBlock
        {
            Text = item.Kind == EventKind.AllDay ? "Hele dagen" : Format.Range(item.Start, item.End, zone),
            FontSize = 12,
            Foreground = Resource(ongoing ? "StatusBrush" : "TextSecondary"),
            FontWeight = ongoing ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        grid.Children.Add(time);

        var title = new TextBlock
        {
            Text = item.Title,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = Resource("TextPrimary"),
            FontWeight = ongoing ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = Format.Join(item.Title, item.Course, item.Location),
        };
        Grid.SetColumn(title, 1);
        grid.Children.Add(title);

        if (!string.IsNullOrWhiteSpace(item.Location))
        {
            var room = new TextBlock
            {
                Text = Format.Truncate(item.Location, 22),
                FontSize = 12,
                Foreground = Resource("TextSecondary"),
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(room, 2);
            grid.Children.Add(room);
        }
        return grid;
    }

    private void RenderDeadlines(List<CalendarEvent> deadlines, int days, DateTimeOffset now, TimeZoneInfo zone, bool dark)
    {
        DeadlinesTitle.Text = $"Deadlines de næste {days} dage";
        DeadlinesPanel.Children.Clear();
        if (deadlines.Count == 0)
        {
            DeadlinesPanel.Children.Add(TextLine("Ingen deadlines.", secondary: true));
            return;
        }
        foreach (var deadline in deadlines.Take(MaxRows))
        {
            var color = Theme.Frozen(Theme.DeadlineColor(deadline.Start - now, dark));
            var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var dot = new Ellipse { Width = 8, Height = 8, Fill = color, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            grid.Children.Add(dot);

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = deadline.Title, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Resource("TextPrimary") });
            if (!string.IsNullOrWhiteSpace(deadline.Course))
            {
                text.Children.Add(new TextBlock { Text = deadline.Course, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Resource("TextSecondary") });
            }
            text.ToolTip = Format.Join(deadline.Title, deadline.Course);
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);

            var when = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            when.Children.Add(new TextBlock { Text = Format.DayAndClock(deadline.Start, now, zone), FontSize = 12, Foreground = color, HorizontalAlignment = HorizontalAlignment.Right });
            when.Children.Add(new TextBlock { Text = Format.Until(deadline.Start, now), FontSize = 11, Foreground = Resource("TextSecondary"), HorizontalAlignment = HorizontalAlignment.Right });
            Grid.SetColumn(when, 2);
            grid.Children.Add(when);

            DeadlinesPanel.Children.Add(grid);
        }
        if (deadlines.Count > MaxRows) DeadlinesPanel.Children.Add(TextLine($"+{deadlines.Count - MaxRows} flere", secondary: true));
    }

    private TextBlock TextLine(string text, bool secondary) => new()
    {
        Text = text,
        TextTrimming = TextTrimming.CharacterEllipsis,
        Foreground = Resource(secondary ? "TextSecondary" : "TextPrimary"),
        FontSize = secondary ? 12 : 13,
        Margin = new Thickness(0, 2, 0, 2),
    };
}
