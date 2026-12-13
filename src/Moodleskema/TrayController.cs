using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Win32;
using Moodleskema.Core;
using Forms = System.Windows.Forms;

namespace Moodleskema;

/// <summary>
/// The icon by the clock. Fetches the calendar on a timer, and every half minute redraws the icon
/// and shows reminders from what it already has, so they come on time without asking Moodle each time.
/// </summary>
internal sealed class TrayController : IDisposable
{
    private const string FallbackMoodlePage = "https://www.moodle.aau.dk/calendar/view.php?view=upcoming";

    private readonly Storage storage;
    private readonly ScheduleService service = new(new HttpTextFetcher().GetAsync);
    private readonly Forms.NotifyIcon notifyIcon = new();
    private readonly DispatcherTimer fetchTimer = new();
    private readonly DispatcherTimer tickTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private readonly FlyoutWindow flyout = new();
    private readonly Forms.ToolStripMenuItem autostartItem;

    private Settings settings;
    private NotificationState state;
    private Snapshot? latest;
    private string? lastError;
    private bool refreshing;
    private bool settingsOpen;
    private Icon? icon;
    private IntPtr iconHandle = IntPtr.Zero;
    private string iconKey = "";

    public TrayController(Storage storage)
    {
        this.storage = storage;
        var firstRun = !storage.SettingsExist;
        settings = storage.LoadSettings();
        state = storage.LoadState();
        if (firstRun)
        {
            storage.SaveSettings(settings);
            Autostart.Set(true);
        }

        autostartItem = new Forms.ToolStripMenuItem("Start med Windows") { CheckOnClick = true };
        autostartItem.CheckedChanged += (_, _) => Autostart.Set(autostartItem.Checked);
        notifyIcon.ContextMenuStrip = BuildMenu();
        notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) ToggleFlyout();
        };
        notifyIcon.BalloonTipClicked += (_, _) =>
        {
            if (settings.HasCalendar) ShowFlyout();
            else OpenSettings();
        };
        UpdateIcon();
        notifyIcon.Visible = true;

        flyout.RefreshRequested += (_, _) => _ = RefreshAsync();
        flyout.SettingsRequested += (_, _) => OpenSettings();
        flyout.MoodleRequested += (_, _) => SettingsWindow.OpenInBrowser(CalendarLink.MoodleCalendarPage(settings.CalendarUrl) ?? FallbackMoodlePage);

        fetchTimer.Interval = TimeSpan.FromMinutes(settings.RefreshMinutes);
        fetchTimer.Tick += (_, _) => _ = RefreshAsync();
        fetchTimer.Start();
        tickTimer.Tick += (_, _) => OnTick();
        tickTimer.Start();

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        if (!settings.HasCalendar)
        {
            notifyIcon.ShowBalloonTip(
                8000,
                "Moodleskema kører ved uret",
                "Klik her og indsæt dit kalenderlink fra Moodle, så viser ikonet din næste time.",
                Forms.ToolTipIcon.None);
            if (firstRun) dispatcher.BeginInvoke(new Action(OpenSettings), DispatcherPriority.ApplicationIdle);
        }
        _ = RefreshAsync();
    }

    private Forms.ContextMenuStrip BuildMenu()
    {
        var menu = new Forms.ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
        var show = new Forms.ToolStripMenuItem("Vis skema", null, (_, _) => ShowFlyout());
        show.Font = new Font(show.Font, FontStyle.Bold);
        menu.Items.Add(show);
        menu.Items.Add(new Forms.ToolStripMenuItem("Opdatér nu", null, (_, _) => _ = RefreshAsync()));
        menu.Items.Add(new Forms.ToolStripMenuItem("Åbn Moodle", null,
            (_, _) => SettingsWindow.OpenInBrowser(CalendarLink.MoodleCalendarPage(settings.CalendarUrl) ?? FallbackMoodlePage)));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Indstillinger …", null, (_, _) => OpenSettings()));
        menu.Items.Add(autostartItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Afslut", null, (_, _) => System.Windows.Application.Current.Shutdown()));
        menu.Opening += (_, _) => autostartItem.Checked = Autostart.IsEnabled();
        return menu;
    }

    private async Task RefreshAsync()
    {
        if (refreshing) return;
        if (!settings.HasCalendar)
        {
            latest = null;
            lastError = null;
            UpdateIcon();
            if (flyout.IsVisible) RenderFlyout();
            return;
        }

        refreshing = true;
        if (flyout.IsVisible) RenderFlyout();
        try
        {
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var now = DateTimeOffset.Now;
            var snapshot = await service.GetSnapshotAsync(settings, now, TimeZoneInfo.Local, cancel.Token);
            latest = snapshot;
            lastError = null;

            var toasts = NotificationPlanner.PlanChanges(snapshot.Events, settings, state, now, TimeZoneInfo.Local);
            toasts.AddRange(NotificationPlanner.PlanReminders(snapshot.Events, settings, state, now, TimeZoneInfo.Local));
            storage.SaveState(state);
            ShowToasts(toasts);
        }
        catch (CalendarException error)
        {
            // The old calendar is still good to show; only say that it could not be refreshed.
            lastError = error.Message;
            storage.Log($"Kalender ({CalendarLink.Mask(settings.CalendarUrl)}): {error.Message}");
        }
        catch (OperationCanceledException)
        {
            lastError = "Moodle svarede ikke i tide.";
            storage.Log(lastError);
        }
        catch (Exception error)
        {
            lastError = "Kalenderen kunne ikke læses.";
            storage.Log($"{error.GetType().Name}: {error.Message}");
        }
        finally
        {
            refreshing = false;
            UpdateIcon();
            if (flyout.IsVisible) RenderFlyout();
        }
    }

    private void OnTick()
    {
        if (latest is { } snapshot)
        {
            var toasts = NotificationPlanner.PlanReminders(snapshot.Events, settings, state, DateTimeOffset.Now, TimeZoneInfo.Local);
            if (toasts.Count > 0)
            {
                storage.SaveState(state);
                ShowToasts(toasts);
            }
        }
        UpdateIcon();
        if (flyout.IsVisible && !refreshing) RenderFlyout();
    }

    private IconStatus CurrentStatus(DateTimeOffset now)
    {
        if (!settings.HasCalendar) return IconStatus.Setup;
        if (latest is null) return IconStatus.Unknown;
        return Schedule.Status(latest.Events, now, TimeZoneInfo.Local, settings.ReminderMinutes);
    }

    private void UpdateIcon()
    {
        var now = DateTimeOffset.Now;
        var status = CurrentStatus(now);
        var text = Schedule.IconText(status, latest?.Events ?? Array.Empty<CalendarEvent>(), now, TimeZoneInfo.Local);
        var key = $"{status}|{text}";
        if (key != iconKey)
        {
            SetIcon(status, text);
            iconKey = key;
        }
        notifyIcon.Text = Format.Truncate(TooltipText(status, now), 127);
    }

    private string TooltipText(IconStatus status, DateTimeOffset now)
    {
        var zone = TimeZoneInfo.Local;
        if (status == IconStatus.Setup) return "Moodleskema\nKlik og indsæt dit kalenderlink fra Moodle";
        if (latest is null) return $"Moodleskema\n{lastError ?? "Henter skemaet …"}";

        var lines = new List<string>();
        var events = latest.Events;
        if (Schedule.Current(events, now) is { } current)
        {
            lines.Add($"Nu: {Format.Join(current.Title, current.Location)}");
            lines.Add($"Slutter {Format.Clock(current.End, zone)}");
        }
        else if (Schedule.Next(events, now) is { } next)
        {
            var when = Format.Day(next.Start, now, zone) == "i dag" ? Format.Clock(next.Start, zone) : Format.DayAndClock(next.Start, now, zone);
            lines.Add($"Næste: {when} {next.Title}");
            if (next.Location is not null) lines.Add(next.Location);
        }
        else
        {
            lines.Add("Ingen undervisning forude");
        }
        if (Schedule.Deadlines(events, now, 1).FirstOrDefault() is { } deadline)
        {
            lines.Add($"Deadline {Format.DayAndClock(deadline.Start, now, zone)}: {deadline.Title}");
        }
        if (lastError is not null) lines.Add("Kunne ikke opdatere");
        return string.Join("\n", lines);
    }

    private void SetIcon(IconStatus status, string text)
    {
        var newIcon = TrayIconRenderer.Render(status, text, out var newHandle);
        notifyIcon.Icon = newIcon;
        icon?.Dispose();
        if (iconHandle != IntPtr.Zero) TrayIconRenderer.DestroyIcon(iconHandle);
        icon = newIcon;
        iconHandle = newHandle;
    }

    private void ShowToasts(IReadOnlyList<Toast> toasts)
    {
        if (toasts.Count == 0) return;
        var title = toasts.Count == 1 ? toasts[0].Title : $"Moodleskema: {toasts.Count} nyheder";
        var text = toasts.Count == 1 ? toasts[0].Text : string.Join("\n", toasts.Select(t => t.Title));
        notifyIcon.ShowBalloonTip(10000, Format.Truncate(title, 63), Format.Truncate(text, 255), Forms.ToolTipIcon.None);
    }

    private void RenderFlyout() => flyout.Render(latest, settings, lastError, refreshing, DateTimeOffset.Now);

    private void ToggleFlyout()
    {
        if (flyout.IsVisible)
        {
            flyout.Hide();
            return;
        }
        // A click on the icon first closes an open flyout (it loses focus); don't open it again straight away.
        if (DateTime.UtcNow - flyout.HiddenAt < TimeSpan.FromMilliseconds(400)) return;
        ShowFlyout();
    }

    private void ShowFlyout()
    {
        RenderFlyout();
        flyout.ShowNearTray();
    }

    private void OpenSettings()
    {
        if (settingsOpen) return;
        settingsOpen = true;
        flyout.Hide();
        try
        {
            var window = new SettingsWindow(settings, Autostart.IsEnabled(),
                (candidate, cancel) => service.GetSnapshotAsync(candidate, DateTimeOffset.Now, TimeZoneInfo.Local, cancel));
            if (window.ShowDialog() != true) return;

            var newCalendar = window.Result.CalendarUrl != settings.CalendarUrl;
            settings = window.Result.Normalized();
            storage.SaveSettings(settings);
            Autostart.Set(window.StartWithWindows);
            if (newCalendar)
            {
                // Another calendar: what is in it now is the starting point, not news.
                state = new NotificationState();
                storage.SaveState(state);
                latest = null;
                lastError = null;
            }
            fetchTimer.Interval = TimeSpan.FromMinutes(settings.RefreshMinutes);
            UpdateIcon();
            _ = RefreshAsync();
        }
        finally
        {
            settingsOpen = false;
        }
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) dispatcher.BeginInvoke(new Action(() => _ = RefreshAsync()));
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General) return;
        dispatcher.BeginInvoke(new Action(() =>
        {
            Theme.Apply(System.Windows.Application.Current.Resources, Theme.IsDark());
            if (flyout.IsVisible) RenderFlyout();
        }));
    }

    public void Dispose()
    {
        fetchTimer.Stop();
        tickTimer.Stop();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        notifyIcon.Visible = false;
        notifyIcon.Dispose();
        flyout.Close();
        icon?.Dispose();
        if (iconHandle != IntPtr.Zero) TrayIconRenderer.DestroyIcon(iconHandle);
    }
}
