using System.Text.Json;

namespace Moodleskema.Core;

/// <summary>
/// Settings and notification memory as two small JSON files in %APPDATA%\Moodleskema.
/// The calendar link holds a personal token, so it is stored scrambled by <c>protect</c>
/// (on Windows: DPAPI, readable only by the same Windows user).
/// </summary>
public sealed class Storage
{
    private const string ProtectedPrefix = "beskyttet:";
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string directory;
    private readonly Func<string, string>? protect;
    private readonly Func<string, string>? unprotect;

    public Storage(string? directory = null, Func<string, string>? protect = null, Func<string, string>? unprotect = null)
    {
        this.directory = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Moodleskema");
        this.protect = protect;
        this.unprotect = unprotect;
    }

    public string Directory => directory;
    private string SettingsPath => Path.Combine(directory, "settings.json");
    private string StatePath => Path.Combine(directory, "state.json");

    public bool SettingsExist => File.Exists(SettingsPath);

    public Settings LoadSettings()
    {
        var stored = Read<Settings>(SettingsPath) ?? new Settings();
        var url = stored.CalendarUrl ?? "";
        if (url.StartsWith(ProtectedPrefix, StringComparison.Ordinal))
        {
            try
            {
                url = unprotect is null ? "" : unprotect(url[ProtectedPrefix.Length..]);
            }
            catch (Exception)
            {
                // Copied from another user or machine: the link has to be pasted in again.
                url = "";
            }
        }
        return (stored with { CalendarUrl = url }).Normalized();
    }

    public void SaveSettings(Settings settings)
    {
        var clean = settings.Normalized();
        var url = clean.CalendarUrl;
        if (url.Length > 0 && protect is not null) url = ProtectedPrefix + protect(url);
        Write(SettingsPath, clean with { CalendarUrl = url });
    }

    public NotificationState LoadState() => Read<NotificationState>(StatePath) ?? new NotificationState();

    public void SaveState(NotificationState state) => Write(StatePath, state);

    private static T? Read<T>(string path) where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) : null;
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    private void Write<T>(string path, T value)
    {
        System.IO.Directory.CreateDirectory(directory);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(value, Options));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>Appends a line to fejl.log. Callers never pass the calendar link (see <see cref="CalendarLink.Mask"/>).</summary>
    public void Log(string message)
    {
        try
        {
            System.IO.Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "fejl.log"), $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // logging must never be the thing that fails
        }
    }
}
