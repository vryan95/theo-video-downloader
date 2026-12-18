using VideoDownloader.Models;
using VideoDownloader.Services;

namespace VideoDownloader.Tests;

/// <summary>
/// Real network test: installs/updates yt-dlp from GitHub and downloads a 19-second public video.
/// Run with RUN_INTEGRATION=1.
/// </summary>
public class IntegrationTests
{
    [Theory]
    [InlineData(DownloadKind.Audio, ".mp3")]
    [InlineData(DownloadKind.Video, ".mp4")]
    public async Task Downloads_real_video(DownloadKind kind, string extension)
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("RUN_INTEGRATION") == "1", "Set RUN_INTEGRATION=1");

        var ct = TestContext.Current.CancellationToken;
        var tools = new ToolManager();
        await tools.EnsureYtDlpAsync(checkForUpdate: true, null, ct);
        await tools.EnsureJsRuntimeAsync(null, ct);
        await tools.EnsureFfmpegAsync(null, ct);
        Assert.NotNull(tools.YtDlpPath);
        Assert.NotNull(tools.YtDlpVersion);

        var folder = Path.Combine(Path.GetTempPath(), "vd-test-" + Guid.NewGuid().ToString("N"));
        var settings = new AppSettings { VideoFolder = folder, AudioFolder = folder, VideoQuality = VideoQuality.P480 };
        var reports = new List<DownloadProgress>();

        var result = await new DownloadService(tools).DownloadAsync(
            "https://www.youtube.com/watch?v=jNQXAC9IVRw", kind, settings, "en",
            new SyncProgress<DownloadProgress>(reports.Add), ct);

        var file = Assert.Single(result.Files);
        Assert.EndsWith(extension, file);
        Assert.True(new FileInfo(file).Length > 50_000);
        Assert.Contains(reports, r => r.Stage == DownloadStage.Downloading && r.Fraction > 0);
        Assert.Contains(reports, r => r.Title == "Me at the zoo");
        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public async Task Queue_downloads_one_after_another_and_records_history()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("RUN_INTEGRATION") == "1", "Set RUN_INTEGRATION=1");

        var ct = TestContext.Current.CancellationToken;
        var tools = new ToolManager();
        await tools.EnsureYtDlpAsync(checkForUpdate: false, null, ct);
        await tools.EnsureJsRuntimeAsync(null, ct);
        await tools.EnsureFfmpegAsync(null, ct);

        var folder = Path.Combine(Path.GetTempPath(), "vd-queue-" + Guid.NewGuid().ToString("N"));
        var settings = new SettingsService(Path.Combine(folder, "settings.json"));
        settings.Current.VideoFolder = Path.Combine(folder, "Videos");
        settings.Current.AudioFolder = Path.Combine(folder, "Music");
        settings.Current.VideoQuality = VideoQuality.P480;
        var history = new HistoryService(Path.Combine(folder, "history.json"));
        Directory.CreateDirectory(folder);
        var queue = new VideoDownloader.ViewModels.DownloadQueue(new DownloadService(tools), settings, history) { CanStart = true };

        var finished = new TaskCompletionSource();
        var maxBusy = 0;
        queue.ItemFinished += (_, _) => { if (history.Entries.Count == 2) finished.TrySetResult(); };
        queue.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(queue.Current) && queue.Current is not null) maxBusy++;
        };

        queue.Enqueue("https://www.youtube.com/watch?v=jNQXAC9IVRw", DownloadKind.Audio);
        queue.Enqueue("https://www.youtube.com/watch?v=jNQXAC9IVRw", DownloadKind.Video);
        Assert.Single(queue.Waiting); // the first started right away, the second waits

        await finished.Task.WaitAsync(TimeSpan.FromMinutes(3), ct);
        Assert.Equal(2, maxBusy);
        Assert.All(history.Entries, e => Assert.True(e.Succeeded));
        Assert.EndsWith(".mp4", history.Entries[0].Files[0]); // newest first
        Assert.EndsWith(".mp3", history.Entries[1].Files[0]);
        Assert.StartsWith(Path.Combine(folder, "Videos"), history.Entries[0].Files[0]);
        Assert.StartsWith(Path.Combine(folder, "Music"), history.Entries[1].Files[0]);
        Directory.Delete(folder, recursive: true);
    }

    private sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) { lock (this) report(value); }
    }
}
