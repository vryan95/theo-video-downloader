using System.Runtime.InteropServices;

namespace VideoDownloader.Services;

/// <summary>Per-user locations for settings and helper tools (yt-dlp, ffmpeg).</summary>
public static class AppPaths
{
    public static string DataDir { get; } = Ensure(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
        "VideoDownloader"));

    public static string ToolsDir { get; } = Ensure(Path.Combine(DataDir, "tools"));

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");

    public static string LogFile => Path.Combine(DataDir, "last-download.log");

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static string DefaultDownloadFolder
    {
        get
        {
            var downloads = TryXdgDir("XDG_DOWNLOAD_DIR") ?? Path.Combine(Home, "Downloads");
            return Directory.Exists(downloads) ? downloads : Home;
        }
    }

    /// <summary>The computer's own Videos folder (Movies on macOS), where media players look first.</summary>
    public static string DefaultVideoFolder => ExistingOrDownloads(
        OperatingSystem.IsWindows() ? Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)
        : OperatingSystem.IsMacOS() ? Path.Combine(Home, "Movies")
        : TryXdgDir("XDG_VIDEOS_DIR") ?? Path.Combine(Home, "Videos"));

    /// <summary>The computer's own Music folder.</summary>
    public static string DefaultAudioFolder => ExistingOrDownloads(
        OperatingSystem.IsWindows() ? Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)
        : OperatingSystem.IsMacOS() ? Path.Combine(Home, "Music")
        : TryXdgDir("XDG_MUSIC_DIR") ?? Path.Combine(Home, "Music"));

    private static string ExistingOrDownloads(string? folder) =>
        !string.IsNullOrEmpty(folder) && Directory.Exists(folder) ? folder : DefaultDownloadFolder;

    public static string ExeSuffix => OperatingSystem.IsWindows() ? ".exe" : "";

    public static bool IsArm64 => RuntimeInformation.OSArchitecture == Architecture.Arm64;

    private static string Ensure(string dir)
    {
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Reads a Linux user folder (e.g. XDG_MUSIC_DIR) from ~/.config/user-dirs.dirs, which follows the user's language.</summary>
    private static string? TryXdgDir(string key)
    {
        if (!OperatingSystem.IsLinux()) return null;
        try
        {
            var cfg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") ?? Path.Combine(Home, ".config");
            var file = Path.Combine(cfg, "user-dirs.dirs");
            if (!File.Exists(file)) return null;
            foreach (var line in File.ReadLines(file))
            {
                if (!line.StartsWith(key + "=", StringComparison.Ordinal)) continue;
                var value = line[(key.Length + 1)..].Trim('"').Replace("$HOME", Home);
                return Directory.Exists(value) ? value : null;
            }
        }
        catch { /* fall back to the English default */ }
        return null;
    }

    public static void MakeExecutable(string path)
    {
        if (OperatingSystem.IsWindows()) return;
        File.SetUnixFileMode(path,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
            UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
            UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
    }
}
