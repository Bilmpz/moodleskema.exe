using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Moodleskema.Core;

namespace Moodleskema;

public partial class SettingsWindow : Window
{
    private const string ExportPage = "https://www.moodle.aau.dk/calendar/export.php";
    private readonly Func<Settings, CancellationToken, Task<Snapshot>> test;

    public SettingsWindow(Settings current, bool startWithWindows, Func<Settings, CancellationToken, Task<Snapshot>> test)
    {
        InitializeComponent();
        Theme.ApplyTitleBar(this);
        this.test = test;
        Result = current;
        StartWithWindows = startWithWindows;

        UrlBox.Text = current.CalendarUrl;
        ReminderBox.ItemsSource = Settings.ReminderChoices.Select(m => $"{m} min").ToList();
        var index = Array.IndexOf(Settings.ReminderChoices, current.ReminderMinutes);
        ReminderBox.SelectedIndex = index >= 0 ? index : Array.IndexOf(Settings.ReminderChoices, 15);
        NotifyLessonsBox.IsChecked = current.NotifyLessons;
        NotifyChangesBox.IsChecked = current.NotifyChanges;
        NotifyDeadlinesBox.IsChecked = current.NotifyDeadlines;
        AutostartBox.IsChecked = startWithWindows;
    }

    public Settings Result { get; private set; }
    public bool StartWithWindows { get; private set; }

    private void OnOpenExport(object sender, RoutedEventArgs e) => OpenInBrowser(ExportPage);

    internal static void OpenInBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // no default browser: nothing to do
        }
    }

    private async void OnTest(object sender, RoutedEventArgs e)
    {
        TestText.Visibility = Visibility.Visible;
        if (!CalendarLink.TryNormalize(UrlBox.Text, out var url))
        {
            TestText.Text = "Det er ikke et gyldigt https-link.";
            return;
        }
        TestButton.IsEnabled = false;
        TestText.Text = "Henter …";
        try
        {
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            var snapshot = await test(Result with { CalendarUrl = url }, cancel.Token);
            var lessons = snapshot.Events.Count(x => x.IsLesson);
            var deadlines = snapshot.Events.Count(x => x.IsDeadline);
            var rooms = snapshot.Events.Count(x => x.IsLesson && x.Location is not null);
            TestText.Text = lessons + deadlines == 0
                ? "Linket virker, men kalenderen er tom. Valgte du alle begivenheder?"
                : $"Virker: {lessons} timer ({rooms} med lokale) og {deadlines} deadlines.";
        }
        catch (CalendarException error)
        {
            TestText.Text = error.Message;
        }
        catch (OperationCanceledException)
        {
            TestText.Text = "Moodle svarede ikke i tide.";
        }
        finally
        {
            TestButton.IsEnabled = true;
        }
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var text = UrlBox.Text.Trim();
        var url = "";
        if (text.Length > 0 && !CalendarLink.TryNormalize(text, out url))
        {
            ShowError("Linket skal starte med https:// (eller webcal://).");
            return;
        }
        var minutes = ReminderBox.SelectedIndex >= 0 ? Settings.ReminderChoices[ReminderBox.SelectedIndex] : 15;
        Result = Result with
        {
            CalendarUrl = url,
            ReminderMinutes = minutes,
            NotifyLessons = NotifyLessonsBox.IsChecked == true,
            NotifyChanges = NotifyChangesBox.IsChecked == true,
            NotifyDeadlines = NotifyDeadlinesBox.IsChecked == true,
        };
        StartWithWindows = AutostartBox.IsChecked == true;
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
