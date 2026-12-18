using System.Diagnostics;
using System.Globalization;
using System.Text;
using VideoDownloader.Models;

namespace VideoDownloader.Services;

public enum DownloadStage { Preparing, Downloading, Processing }

public sealed record DownloadProgress(
    DownloadStage Stage,
    double? Fraction = null,
    TimeSpan? Eta = null,
    string? Title = null,
    int ItemIndex = 1,
    int ItemCount = 1);

public sealed record DownloadResult(IReadOnlyList<string> Files);

/// <summary>A failure with a user-friendly message key (see Assets/Lang) plus raw technical details.</summary>
public sealed class DownloadException(string messageKey, string details) : Exception(details)
{
    public string MessageKey { get; } = messageKey;
    public string Details { get; } = details;
}

public sealed class DownloadService(ToolManager tools)
{
    private const string ProgressPrefix = "VDPROG|";
    private const string InfoPrefix = "VDINFO|";
    private const string FilePrefix = "VDFILE|";

    public async Task<DownloadResult> DownloadAsync(
        string url, DownloadKind kind, AppSettings settings, string languageCode,
        IProgress<DownloadProgress> progress, CancellationToken ct)
    {
        if (tools.YtDlpPath is null)
            throw new DownloadException("Error_ToolsMissing", "yt-dlp is not installed");

        var folder = settings.FolderFor(kind);
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex)
        {
            throw new DownloadException("Error_Folder", ex.Message);
        }

        var psi = new ProcessStartInfo(tools.YtDlpPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = folder,
        };
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        foreach (var arg in BuildArguments(url, kind, settings, folder, languageCode))
            psi.ArgumentList.Add(arg);

        var files = new List<string>();
        var destinations = new List<string>();
        var errors = new StringBuilder();
        var log = new StringBuilder();
        var state = new ParseState();

        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (log) log.AppendLine(e.Data);
            HandleLine(e.Data, state, progress, files, destinations);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (log) log.AppendLine(e.Data);
            if (e.Data.StartsWith("ERROR:", StringComparison.Ordinal))
                lock (errors) errors.AppendLine(e.Data);
        };

        progress.Report(new DownloadProgress(DownloadStage.Preparing));

        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            throw new DownloadException("Error_ToolsMissing", ex.Message);
        }
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        // Kill synchronously on cancel, so closing the window mid-download never leaves yt-dlp running.
        await using var killOnCancel = ct.Register(() =>
        {
            try { process.Kill(entireProcessTree: true); } catch { /* already gone */ }
        });

        try
        {
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            await process.WaitForExitAsync(CancellationToken.None);
            CleanUpPartialFiles(destinations, files);
            throw;
        }

        string details;
        lock (log) details = log.ToString();
        TryWriteLog(details);

        if (process.ExitCode != 0 && files.Count == 0)
        {
            string errorText;
            lock (errors) errorText = errors.ToString();
            throw new DownloadException(ClassifyError(errorText.Length > 0 ? errorText : details), details);
        }

        return new DownloadResult(files);
    }

    internal IEnumerable<string> BuildArguments(string url, DownloadKind kind, AppSettings s, string folder, string languageCode)
    {
        var hasFfmpeg = tools.FfmpegPath is not null;
        var args = new List<string>
        {
            "--ignore-config", "--newline", "--no-colors", "--encoding", "utf-8",
            // Give the file today's date so it appears at the top of "recent" folder views.
            "--no-mtime",
            "--progress-template",
            "download:" + ProgressPrefix + "%(progress.status)s|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress.eta)s",
            "--print", "before_dl:" + InfoPrefix + "%(format_id)s|%(playlist_index)s|%(n_entries)s|%(title)s",
            "--print", "after_move:" + FilePrefix + "%(filepath)s",
            // --print implies --quiet; turn normal output back on so we can follow progress.
            "--no-quiet", "--progress",
            "-P", folder,
        };

        if (s.DownloadPlaylists)
            args.AddRange(["--yes-playlist", "-o", "%(playlist_title,title).80B/%(playlist_index|)s%(playlist_index& - |)s%(title).150B.%(ext)s"]);
        else
            args.AddRange(["--no-playlist", "-o", "%(title).150B.%(ext)s"]);

        if (hasFfmpeg)
            args.AddRange(["--ffmpeg-location", tools.FfmpegPath!]);

        if (tools.JsRuntime is { } js)
            args.AddRange(["--js-runtimes", $"{js.Name}:{js.Path}"]);

        if (kind == DownloadKind.Audio)
            AddAudioArguments(args, s, hasFfmpeg);
        else
            AddVideoArguments(args, s, hasFfmpeg, languageCode);

        if (hasFfmpeg)
            args.Add("--embed-metadata");

        args.AddRange(SplitArguments(s.ExtraArguments));
        args.Add("--");
        args.Add(url);
        return args;
    }

    private static void AddVideoArguments(List<string> args, AppSettings s, bool hasFfmpeg, string languageCode)
    {
        var sort = new List<string>();
        var height = s.VideoQuality switch
        {
            VideoQuality.P1080 => 1080,
            VideoQuality.P720 => 720,
            VideoQuality.P480 => 480,
            _ => 0,
        };
        if (height > 0) sort.Add($"res:{height}");

        var mp4 = s.VideoContainer == VideoContainer.Mp4;
        if (mp4 && s.PreferCompatibleVideo) sort.Add("vcodec:h264");
        if (mp4) sort.Add("ext:mp4:m4a");

        // Without ffmpeg, separate video+audio streams can't be merged: take the best single file.
        args.AddRange(["-f", hasFfmpeg ? "bv*+ba/b" : "b"]);
        if (sort.Count > 0) args.AddRange(["-S", string.Join(',', sort)]);

        if (hasFfmpeg)
        {
            args.AddRange(["--merge-output-format", mp4 ? "mp4" : "mkv"]);
            if (s.EmbedThumbnail) args.Add("--embed-thumbnail");
            if (s.DownloadSubtitles)
                args.AddRange(["--write-subs", "--sub-langs", $"{languageCode}.*,en.*", "--embed-subs"]);
        }
    }

    private static void AddAudioArguments(List<string> args, AppSettings s, bool hasFfmpeg)
    {
        if (!hasFfmpeg)
        {
            // No converter available: keep the original audio, preferring the widely playable m4a.
            args.AddRange(["-f", "ba[ext=m4a]/ba/b"]);
            return;
        }

        var format = s.AudioFormat switch
        {
            AudioFormat.M4a => "m4a",
            AudioFormat.Opus => "opus",
            AudioFormat.Wav => "wav",
            _ => "mp3",
        };
        args.AddRange(["-f", "ba/b", "-x", "--audio-format", format, "--audio-quality", "0"]);
        if (s.EmbedThumbnail && s.AudioFormat != AudioFormat.Wav)
            args.Add("--embed-thumbnail");
    }

    private sealed class ParseState
    {
        public int Parts = 1;
        public int PartIndex;
        public string? Title;
        public int ItemIndex = 1;
        public int ItemCount = 1;
        public bool Processing;
    }

    private static readonly string[] ProcessingMarkers =
    [
        "[Merger]", "[ExtractAudio]", "[VideoRemuxer]", "[VideoConvertor]", "[EmbedThumbnail]",
        "[EmbedSubtitle]", "[Metadata]", "[FixupM3u8]", "[FixupM4a]", "[FixupStretched]", "[ThumbnailsConvertor]",
    ];

    private static void HandleLine(string line, ParseState st, IProgress<DownloadProgress> progress,
        List<string> files, List<string> destinations)
    {
        if (line.StartsWith(InfoPrefix, StringComparison.Ordinal))
        {
            var p = line[InfoPrefix.Length..].Split('|', 4);
            st.Parts = p[0].Count(c => c == '+') + 1;
            st.PartIndex = 0;
            st.Processing = false;
            st.ItemIndex = int.TryParse(p[1], out var i) ? i : 1;
            st.ItemCount = int.TryParse(p[2], out var n) ? n : 1;
            st.Title = p.Length > 3 ? p[3] : null;
            progress.Report(new DownloadProgress(DownloadStage.Downloading, 0, null, st.Title, st.ItemIndex, st.ItemCount));
        }
        else if (line.StartsWith(ProgressPrefix, StringComparison.Ordinal))
        {
            var p = line[ProgressPrefix.Length..].Split('|');
            if (p.Length < 5) return;
            var done = ParseDouble(p[1]);
            var total = ParseDouble(p[2]) ?? ParseDouble(p[3]);
            var eta = ParseDouble(p[4]);

            double partFraction = p[0] == "finished" ? 1 : done is not null && total is > 0 ? Math.Clamp(done.Value / total.Value, 0, 1) : 0;
            var overall = Math.Min(1, (Math.Min(st.PartIndex, st.Parts - 1) + partFraction) / st.Parts);
            if (p[0] == "finished") st.PartIndex++;

            progress.Report(new DownloadProgress(DownloadStage.Downloading, overall,
                eta is not null ? TimeSpan.FromSeconds(eta.Value) : null, st.Title, st.ItemIndex, st.ItemCount));
        }
        else if (line.StartsWith(FilePrefix, StringComparison.Ordinal))
        {
            lock (files) files.Add(line[FilePrefix.Length..]);
        }
        else if (line.StartsWith("[download] Destination: ", StringComparison.Ordinal))
        {
            lock (destinations) destinations.Add(line["[download] Destination: ".Length..]);
        }
        else if (!st.Processing && ProcessingMarkers.Any(m => line.StartsWith(m, StringComparison.Ordinal)))
        {
            st.Processing = true;
            progress.Report(new DownloadProgress(DownloadStage.Processing, null, null, st.Title, st.ItemIndex, st.ItemCount));
        }
    }

    private static double? ParseDouble(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

    internal static string ClassifyError(string text)
    {
        bool Has(params string[] needles) => needles.Any(n => text.Contains(n, StringComparison.OrdinalIgnoreCase));

        if (Has("No space left", "Disk full", "not enough space")) return "Error_DiskFull";
        if (Has("Permission denied", "Access is denied", "Read-only file system")) return "Error_Folder";
        if (Has("not a bot", "HTTP Error 429", "Too Many Requests", "rate-limit")) return "Error_Blocked";
        if (Has("Private video", "Sign in to confirm your age", "members-only", "login required", "requires authentication", "account")) return "Error_Private";
        if (Has("Unsupported URL", "is not a valid URL", "No video formats found", "Unable to extract")) return "Error_NotFound";
        if (Has("Video unavailable", "This video is not available", "HTTP Error 404", "has been removed", "not available in your country")) return "Error_Unavailable";
        if (Has("Unable to download webpage", "getaddrinfo", "Name or service not known", "timed out", "Connection", "Network is unreachable", "SSL")) return "Error_Network";
        return "Error_Generic";
    }

    private static void CleanUpPartialFiles(List<string> destinations, List<string> finished)
    {
        foreach (var dest in destinations.Distinct())
        {
            if (finished.Contains(dest)) continue;
            foreach (var candidate in new[] { dest, dest + ".part", dest + ".ytdl" })
            {
                try { if (File.Exists(candidate)) File.Delete(candidate); } catch { /* best effort */ }
            }
        }
    }

    private static void TryWriteLog(string text)
    {
        try { File.WriteAllText(AppPaths.LogFile, text); } catch { /* diagnostics only */ }
    }

    /// <summary>Splits a command line on whitespace, honouring double quotes.</summary>
    internal static IEnumerable<string> SplitArguments(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) yield break;
        var current = new StringBuilder();
        var inQuotes = false;
        var hasToken = false;
        foreach (var c in input)
        {
            if (c == '"') { inQuotes = !inQuotes; hasToken = true; continue; }
            if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (hasToken) yield return current.ToString();
                current.Clear();
                hasToken = false;
                continue;
            }
            current.Append(c);
            hasToken = true;
        }
        if (hasToken) yield return current.ToString();
    }
}
