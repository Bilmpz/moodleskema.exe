using System.Net;
using Moodleskema.Core;
using static Moodleskema.Tests.Fixtures;

namespace Moodleskema.Tests;

public class ServiceTests
{
    private static ScheduleService ServiceReturning(string text) => new((_, _) => Task.FromResult(text));

    [Fact]
    public async Task Reads_the_calendar_through_the_service()
    {
        var text = Calendar(
            Event("UID:1", "SUMMARY:OOP forelæsning", "DTSTART:20261214T091500Z", "DTEND:20261214T110000Z", "LOCATION:0.2.13"),
            Event("UID:2", "SUMMARY:Aflevering 3", "DTSTART:20261214T225900Z", "DTEND:20261214T225900Z"));

        var snapshot = await ServiceReturning(text).GetSnapshotAsync(TestSettings(), At("2026-12-14 07:00"), Cph, CancellationToken.None);

        Assert.Equal(2, snapshot.Events.Count);
        Assert.Equal(At("2026-12-14 07:00"), snapshot.FetchedAt);
    }

    [Fact]
    public async Task A_login_page_instead_of_a_calendar_gives_a_clear_message()
    {
        var service = ServiceReturning("<!DOCTYPE html><html><head><title>AAU Moodle: Log ind</title></head></html>");

        var error = await Assert.ThrowsAsync<CalendarException>(() =>
            service.GetSnapshotAsync(TestSettings(), At("2026-12-14 07:00"), Cph, CancellationToken.None));

        Assert.Contains("Eksportér kalender", error.Message);
    }

    [Fact]
    public async Task Without_a_link_it_asks_for_one()
    {
        var service = ServiceReturning("BEGIN:VCALENDAR\r\nEND:VCALENDAR\r\n");

        var error = await Assert.ThrowsAsync<CalendarException>(() =>
            service.GetSnapshotAsync(new Settings(), At("2026-12-14 07:00"), Cph, CancellationToken.None));

        Assert.Contains("Indstillinger", error.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "virker ikke længere")]
    [InlineData(HttpStatusCode.NotFound, "virker ikke længere")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "fejl 503")]
    public async Task Http_errors_become_danish_messages_without_the_token(HttpStatusCode status, string expected)
    {
        var fetcher = new HttpTextFetcher(new HttpClient(new FakeHandler(_ => new HttpResponseMessage(status))));

        var error = await Assert.ThrowsAsync<CalendarException>(() => fetcher.GetAsync(TestSettings().CalendarUrl, CancellationToken.None));

        Assert.Contains(expected, error.Message);
        Assert.DoesNotContain("hemmelig", error.Message);
        Assert.Equal((int)status, error.Status);
    }

    [Fact]
    public async Task A_network_error_does_not_leak_the_link()
    {
        var url = TestSettings().CalendarUrl;
        var fetcher = new HttpTextFetcher(new HttpClient(new FakeHandler(_ => throw new HttpRequestException($"Kunne ikke forbinde til {url}"))));

        var error = await Assert.ThrowsAsync<CalendarException>(() => fetcher.GetAsync(url, CancellationToken.None));

        Assert.DoesNotContain("hemmelig", error.Message);
        Assert.Contains("kunne ikke nås", error.Message);
    }

    [Fact]
    public void The_link_is_stored_protected_and_read_back()
    {
        var directory = Path.Combine(Path.GetTempPath(), "skema-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            static string Protect(string text) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(new string(text.Reverse().ToArray())));
            static string Unprotect(string text) => new(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(text)).Reverse().ToArray());
            var storage = new Storage(directory, Protect, Unprotect);

            storage.SaveSettings(TestSettings(reminderMinutes: 30));
            var file = File.ReadAllText(Path.Combine(directory, "settings.json"));
            var loaded = storage.LoadSettings();

            Assert.DoesNotContain("hemmelig", file);
            Assert.Contains("beskyttet:", file);
            Assert.Equal(TestSettings().CalendarUrl, loaded.CalendarUrl);
            Assert.Equal(30, loaded.ReminderMinutes);

            // Another Windows user cannot unprotect it: the link is simply gone, nothing crashes.
            var stranger = new Storage(directory, Protect, _ => throw new InvalidOperationException("forkert bruger"));
            Assert.Equal("", stranger.LoadSettings().CalendarUrl);
            Assert.False(stranger.LoadSettings().HasCalendar);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> answer;

        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> answer)
        {
            this.answer = answer;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }
}
