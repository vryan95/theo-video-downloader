using System.Text.Json;
using System.Text.Json.Serialization;
using VideoDownloader.Models;

namespace VideoDownloader.Services;

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
internal partial class SettingsJsonContext : JsonSerializerContext;

public sealed class SettingsService(string? file = null)
{
    // Tests pass their own file so they never touch the user's real settings.
    private readonly string _file = file ?? AppPaths.SettingsFile;

    public AppSettings Current { get; private set; } = new();

    public event EventHandler? Changed;

    public void Load()
    {
        try
        {
            if (File.Exists(_file))
            {
                var json = File.ReadAllText(_file);
                Current = JsonSerializer.Deserialize(json, SettingsJsonContext.Default.AppSettings) ?? new AppSettings();
            }
        }
        catch
        {
            // A corrupt settings file must never stop the app from starting.
            Current = new AppSettings();
        }

        // A folder that was removed (or a USB disk that isn't plugged in) falls back to the default.
        if (string.IsNullOrWhiteSpace(Current.VideoFolder) || !Directory.Exists(Current.VideoFolder))
            Current.VideoFolder = AppPaths.DefaultVideoFolder;
        if (string.IsNullOrWhiteSpace(Current.AudioFolder) || !Directory.Exists(Current.AudioFolder))
            Current.AudioFolder = AppPaths.DefaultAudioFolder;
    }

    public void Save()
    {
        try
        {
            var tmp = _file + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Current, SettingsJsonContext.Default.AppSettings));
            File.Move(tmp, _file, overwrite: true);
        }
        catch
        {
            // Not being able to save settings is not worth bothering the user about.
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
