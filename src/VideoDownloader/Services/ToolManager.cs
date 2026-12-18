using System.IO.Compression;

namespace VideoDownloader.Services;

/// <summary>
/// Keeps the helper programs in place: yt-dlp (updated from its latest GitHub release on every start)
/// and ffmpeg (needed to merge video+audio and to convert audio).
/// </summary>
public sealed class ToolManager
{
    private const string YtDlpRepo = "yt-dlp/yt-dlp";
    private const string FfmpegRepo = "yt-dlp/FFmpeg-Builds";
    private const string DenoRepo = "denoland/deno";

    private string YtDlpLocal => Path.Combine(AppPaths.ToolsDir, "yt-dlp" + AppPaths.ExeSuffix);
    private string YtDlpVersionFile => Path.Combine(AppPaths.ToolsDir, "yt-dlp.version");

    /// <summary>Full path of the yt-dlp executable, or null if none is available.</summary>
    public string? YtDlpPath { get; private set; }

    public string? YtDlpVersion { get; private set; }

    /// <summary>Full path of ffmpeg, or null when not found (downloads then use pre-merged formats only).</summary>
    public string? FfmpegPath { get; private set; }

    /// <summary>
    /// Makes sure yt-dlp exists and is current. Never throws for network problems if a
    /// previously installed copy can still be used.
    /// </summary>
    public async Task EnsureYtDlpAsync(bool checkForUpdate, IProgress<double>? progress, CancellationToken ct)
    {
        var installedVersion = File.Exists(YtDlpVersionFile) ? File.ReadAllText(YtDlpVersionFile).Trim() : null;
        var haveLocal = File.Exists(YtDlpLocal);

        if (haveLocal && !checkForUpdate)
        {
            Use(YtDlpLocal, installedVersion);
            return;
        }

        try
        {
            var release = await GitHubReleases.GetLatestAsync(YtDlpRepo, ct);
            if (haveLocal && release.TagName == installedVersion)
            {
                Use(YtDlpLocal, installedVersion);
                return;
            }

            var asset = PickYtDlpAsset(release) ?? throw new PlatformNotSupportedException("No yt-dlp build for this platform");
            await GitHubReleases.DownloadFileAsync(asset.DownloadUrl, YtDlpLocal, progress, ct);
            AppPaths.MakeExecutable(YtDlpLocal);
            await File.WriteAllTextAsync(YtDlpVersionFile, release.TagName, ct);
            Use(YtDlpLocal, release.TagName);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            if (haveLocal)
            {
                Use(YtDlpLocal, installedVersion);
                return;
            }

            // Offline on first start: fall back to a system-wide yt-dlp if there is one.
            if (FindOnPath("yt-dlp") is { } system)
            {
                Use(system, null);
                return;
            }
            throw;
        }
    }

    private void Use(string path, string? version)
    {
        YtDlpPath = path;
        YtDlpVersion = version;
    }

    private static GitHubAsset? PickYtDlpAsset(GitHubRelease release)
    {
        string[] candidates;
        if (OperatingSystem.IsWindows())
            candidates = AppPaths.IsArm64 ? ["yt-dlp_arm64.exe", "yt-dlp.exe"] : ["yt-dlp.exe"];
        else if (OperatingSystem.IsMacOS())
            candidates = ["yt-dlp_macos"];
        else
            candidates = AppPaths.IsArm64 ? ["yt-dlp_linux_aarch64"] : ["yt-dlp_linux"];

        return candidates
            .Select(name => release.Assets.FirstOrDefault(a => a.Name == name))
            .FirstOrDefault(a => a is not null);
    }

    /// <summary>
    /// Finds ffmpeg. On Windows, where it is almost never installed, a build is downloaded once.
    /// </summary>
    public async Task EnsureFfmpegAsync(IProgress<double>? progress, CancellationToken ct)
    {
        var local = Path.Combine(AppPaths.ToolsDir, "ffmpeg" + AppPaths.ExeSuffix);
        if (File.Exists(local))
        {
            FfmpegPath = local;
            return;
        }

        FfmpegPath = FindOnPath("ffmpeg") ?? FindInCommonLocations("ffmpeg");
        if (FfmpegPath is not null || !OperatingSystem.IsWindows())
            return;

        try
        {
            var release = await GitHubReleases.GetLatestAsync(FfmpegRepo, ct);
            var wanted = AppPaths.IsArm64 ? "ffmpeg-master-latest-winarm64-gpl.zip" : "ffmpeg-master-latest-win64-gpl.zip";
            var asset = release.Assets.FirstOrDefault(a => a.Name == wanted);
            if (asset is null) return;

            var zip = Path.Combine(AppPaths.ToolsDir, "ffmpeg.zip");
            await GitHubReleases.DownloadFileAsync(asset.DownloadUrl, zip, progress, ct);
            using (var archive = ZipFile.OpenRead(zip))
            {
                foreach (var entry in archive.Entries)
                {
                    if (entry.Name is "ffmpeg.exe" or "ffprobe.exe")
                        entry.ExtractToFile(Path.Combine(AppPaths.ToolsDir, entry.Name), overwrite: true);
                }
            }
            File.Delete(zip);
            if (File.Exists(local)) FfmpegPath = local;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Without ffmpeg downloads still work, just limited to single-file formats.
        }
    }

    /// <summary>
    /// yt-dlp needs a JavaScript runtime for YouTube. Use deno/node if installed,
    /// otherwise download Deno once from its latest GitHub release.
    /// </summary>
    public async Task EnsureJsRuntimeAsync(IProgress<double>? progress, CancellationToken ct)
    {
        var local = Path.Combine(AppPaths.ToolsDir, "deno" + AppPaths.ExeSuffix);
        if (File.Exists(local))
        {
            JsRuntime = ("deno", local);
            return;
        }

        if ((FindOnPath("deno") ?? FindInCommonLocations("deno")) is { } deno)
        {
            JsRuntime = ("deno", deno);
            return;
        }
        if ((FindOnPath("node") ?? FindInCommonLocations("node")) is { } node)
        {
            JsRuntime = ("node", node);
            return;
        }

        try
        {
            var arch = AppPaths.IsArm64 ? "aarch64" : "x86_64";
            var os = OperatingSystem.IsWindows() ? "pc-windows-msvc" : OperatingSystem.IsMacOS() ? "apple-darwin" : "unknown-linux-gnu";
            var release = await GitHubReleases.GetLatestAsync(DenoRepo, ct);
            var asset = release.Assets.FirstOrDefault(a => a.Name == $"deno-{arch}-{os}.zip");
            if (asset is null) return;

            var zip = Path.Combine(AppPaths.ToolsDir, "deno.zip");
            await GitHubReleases.DownloadFileAsync(asset.DownloadUrl, zip, progress, ct);
            using (var archive = ZipFile.OpenRead(zip))
            {
                archive.Entries.First(e => e.Name == "deno" + AppPaths.ExeSuffix).ExtractToFile(local, overwrite: true);
            }
            File.Delete(zip);
            AppPaths.MakeExecutable(local);
            JsRuntime = ("deno", local);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Many sites work without it; YouTube may offer fewer formats.
        }
    }

    /// <summary>Runtime name and path passed to yt-dlp's --js-runtimes, if any.</summary>
    public (string Name, string Path)? JsRuntime { get; private set; }

    private static string? FindOnPath(string name)
    {
        var paths = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        foreach (var dir in paths)
        {
            var candidate = Path.Combine(dir, name + AppPaths.ExeSuffix);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private static string? FindInCommonLocations(string name)
    {
        // GUI apps on macOS don't inherit the shell PATH, so Homebrew/MacPorts are not on it.
        string[] dirs = ["/opt/homebrew/bin", "/usr/local/bin", "/opt/local/bin", "/usr/bin", "/snap/bin"];
        if (OperatingSystem.IsWindows()) return null;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return dirs.Append(Path.Combine(home, ".deno", "bin"))
            .Select(d => Path.Combine(d, name))
            .FirstOrDefault(File.Exists);
    }
}
