namespace VideoDownloader.Models;

public enum DownloadKind { Video, Audio }

public enum VideoQuality { Best, P1080, P720, P480 }

public enum VideoContainer { Mp4, Mkv }

public enum AudioFormat { Mp3, M4a, Opus, Wav }

public enum TextSize { Normal, Large, ExtraLarge }

public enum AppTheme { System, Light, Dark }

public sealed class AppSettings
{
    /// <summary>Two-letter language code, or null to follow the operating system.</summary>
    public string? Language { get; set; }

    /// <summary>Where videos are saved. Default: the computer's Videos folder.</summary>
    public string? VideoFolder { get; set; }

    /// <summary>Where audio is saved. Default: the computer's Music folder.</summary>
    public string? AudioFolder { get; set; }

    public string FolderFor(DownloadKind kind) =>
        (kind == DownloadKind.Audio ? AudioFolder : VideoFolder) ?? Services.AppPaths.DefaultDownloadFolder;

    public DownloadKind LastKind { get; set; } = DownloadKind.Video;

    public VideoQuality VideoQuality { get; set; } = VideoQuality.P1080;
    public VideoContainer VideoContainer { get; set; } = VideoContainer.Mp4;

    /// <summary>Prefer H.264/AAC so files play on every TV, phone and old PC.</summary>
    public bool PreferCompatibleVideo { get; set; } = true;

    public AudioFormat AudioFormat { get; set; } = AudioFormat.Mp3;

    public bool DownloadPlaylists { get; set; }
    public bool EmbedThumbnail { get; set; } = true;
    public bool DownloadSubtitles { get; set; }

    public TextSize TextSize { get; set; } = TextSize.Normal;

    /// <summary>Light, dark, or follow the operating system.</summary>
    public AppTheme Theme { get; set; } = AppTheme.System;

    /// <summary>System notification when a download finishes while the app is in the background.</summary>
    public bool ShowNotifications { get; set; } = true;

    /// <summary>The "New here? See how to copy a link" tip was closed.</summary>
    public bool SeenCopyHelpTip { get; set; }

    public bool AutoUpdateApp { get; set; } = true;
    public bool AutoUpdateYtDlp { get; set; } = true;

    /// <summary>Extra raw yt-dlp arguments for power users.</summary>
    public string? ExtraArguments { get; set; }
}
