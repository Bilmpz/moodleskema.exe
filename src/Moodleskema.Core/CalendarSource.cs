namespace Moodleskema.Core;

/// <summary>The calendar could not be fetched or read. The message is meant for the user and never contains the link.</summary>
public sealed class CalendarException : Exception
{
    public CalendarException(string message, int? status = null)
        : base(message)
    {
        Status = status;
    }

    public int? Status { get; }
}

/// <summary>Fetches the text behind a link. Throws <see cref="CalendarException"/> on failure.</summary>
public delegate Task<string> TextFetcher(string url, CancellationToken cancellationToken);

public sealed class HttpTextFetcher
{
    private const long MaxBytes = 10 * 1024 * 1024;
    private readonly HttpClient http;

    public HttpTextFetcher(HttpClient? client = null)
    {
        http = client ?? CreateClient();
    }

    public static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = MaxBytes };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", AppInfo.UserAgent);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "text/calendar, text/plain;q=0.9, */*;q=0.1");
        return client;
    }

    public async Task<string> GetAsync(string url, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // The exception text can contain the link and its token, so it is not passed on.
            throw new CalendarException("Moodle kunne ikke nås. Tjek internettet.");
        }

        using (response)
        {
            var status = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode)
            {
                throw status is 401 or 403 or 404
                    ? new CalendarException("Kalenderlinket virker ikke længere. Hent et nyt i Moodle.", status)
                    : new CalendarException($"Moodle svarede med fejl {status}. Prøver igen senere.", status);
            }
            try
            {
                return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                throw new CalendarException("Svaret fra Moodle blev afbrudt. Prøver igen senere.");
            }
        }
    }
}

/// <summary>Fetches and reads the calendar.</summary>
public sealed class ScheduleService
{
    private readonly TextFetcher fetch;

    public ScheduleService(TextFetcher fetch)
    {
        this.fetch = fetch;
    }

    public async Task<Snapshot> GetSnapshotAsync(Settings settings, DateTimeOffset now, TimeZoneInfo zone, CancellationToken cancellationToken)
    {
        if (!CalendarLink.TryNormalize(settings.CalendarUrl, out var url))
        {
            throw new CalendarException("Indsæt dit kalenderlink fra Moodle under Indstillinger.");
        }
        var text = await fetch(url, cancellationToken).ConfigureAwait(false);
        if (!ICal.LooksLikeCalendar(text))
        {
            // Typically a login page: the link is missing its token, or it is the page link instead of the export link.
            throw new CalendarException("Linket gav ikke en kalender. Brug linket fra \"Eksportér kalender\" i Moodle.");
        }
        var events = ICal.Parse(text, zone);
        return new Snapshot(now, events);
    }
}
