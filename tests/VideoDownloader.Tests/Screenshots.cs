#pragma warning disable CS0618 // Bitmap.Save(string) is fine for test output
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using VideoDownloader.Localization;
using VideoDownloader.Models;
using VideoDownloader.Services;
using VideoDownloader.ViewModels;
using VideoDownloader.Views;

[assembly: AvaloniaTestApplication(typeof(VideoDownloader.Tests.TestAppBuilder))]

namespace VideoDownloader.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>
/// Renders every screen to PNG (set SCREENSHOT_DIR) so the UI can be reviewed without a display.
/// </summary>
public class Screenshots
{
    private static readonly string? OutDir = Environment.GetEnvironmentVariable("SCREENSHOT_DIR");

    [AvaloniaTheory]
    [InlineData("en", false)]
    [InlineData("nl", false)]
    [InlineData("en", true)]
    public void Render_all_screens(string lang, bool dark)
    {
        Localizer.Instance.SetLanguage(lang);
        Application.Current!.RequestedThemeVariant = dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        var prefix = dark ? $"{lang}-dark" : lang;
        var settings = new SettingsService(Path.Combine(Path.GetTempPath(), $"vd-shot-settings-{Guid.NewGuid():N}.json"));
        settings.Current.VideoFolder = "/home/user/Videos";
        settings.Current.AudioFolder = "/home/user/Music";
        var tools = new ToolManager();
        var historyFile = Path.Combine(Path.GetTempPath(), $"vd-history-{Guid.NewGuid():N}.json");
        var history = new HistoryService(historyFile);
        var queue = new DownloadQueue(new DownloadService(tools), settings, history);
        var vm = new MainWindowViewModel(settings, tools, new AppUpdater(), queue,
            new HistoryViewModel(history, queue), new SettingsViewModel(settings, tools));

        var window = new MainWindow(settings);
        window.Show();
        window.DataContext = vm; // after Show so startup update checks don't run

        void Snap(string name)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            if (OutDir is null) return;
            Directory.CreateDirectory(OutDir);
            frame!.Save(Path.Combine(OutDir, $"{prefix}-{name}.png"));
        }

        vm.ToolsReady = true;
        queue.CanStart = false; // keep the fake queue below from starting real downloads
        vm.FooterText = Localizer.Instance["Footer_Ready"];
        Snap("01-download-empty");
        vm.ShowFirstRunTip = false;

        vm.Url = "not a link";
        Snap("02-download-invalid");
        vm.Url = "";

        // A download in progress with two more waiting.
        var current = new QueueItem("https://www.youtube.com/watch?v=jNQXAC9IVRw", DownloadKind.Audio)
            { Status = QueueItemStatus.Downloading };
        current.Report(new DownloadProgress(DownloadStage.Downloading, 0.42, TimeSpan.FromSeconds(70), "Me at the zoo"));
        queue.Current = current;
        queue.Waiting.Add(new QueueItem("https://www.youtube.com/watch?v=aaaa", DownloadKind.Video));
        queue.Waiting.Add(new QueueItem("https://vimeo.com/123456", DownloadKind.Audio));
        vm.Url = "https://www.youtube.com/watch?v=bbbb";
        Snap("03-download-busy");
        vm.Url = "";

        vm.CurrentPage = Page.Queue;
        Snap("04-queue");

        history.Add(new HistoryEntry { Url = "https://x/1", Title = "Grandma's 80th birthday party - full video", Kind = DownloadKind.Video,
            Files = ["/nonexistent/a.mp4"], Succeeded = true, FinishedAt = new DateTimeOffset(2026, 12, 17, 14, 5, 0, TimeSpan.Zero) });
        history.Add(new HistoryEntry { Url = "https://x/2", Title = "Private concert", Kind = DownloadKind.Audio,
            Succeeded = false, ErrorKey = "Error_Private", FinishedAt = new DateTimeOffset(2026, 12, 18, 9, 30, 0, TimeSpan.Zero) });
        var existing = Path.Combine(Path.GetTempPath(), "Me at the zoo.mp3");
        File.WriteAllText(existing, "x");
        history.Add(new HistoryEntry { Url = "https://x/3", Title = "Me at the zoo", Kind = DownloadKind.Audio,
            Files = [existing], Succeeded = true, FinishedAt = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero) });
        vm.CurrentPage = Page.History;
        Snap("05-history-with-progress");

        vm.History.AskClearCommand.Execute(null);
        Snap("06-history-confirm-clear");
        vm.History.CancelClearCommand.Execute(null);

        // Finished: result card on the Download page.
        queue.Waiting.Clear();
        current.MarkDone([existing]);
        queue.Current = null;
        queue.LastFinished = current;
        vm.CurrentPage = Page.Download;
        Snap("07-download-done");

        var failed = new QueueItem("https://example.com/video", DownloadKind.Video);
        failed.MarkFailed("Error_NotFound", "ERROR: [generic] Unsupported URL: https://example.com/video");
        queue.LastFinished = failed;
        Snap("08-download-error");

        queue.LastFinished = null;
        vm.CurrentPage = Page.Queue;
        Snap("09-queue-empty");

        vm.CurrentPage = Page.Settings;
        Snap("10-settings");

        // Help: the first question, every step picture, and the "did it work?" results.
        vm.OpenHelpCommand.Execute(null);
        Snap("11-help-choose");
        foreach (var (source, pictures) in new[]
                 {
                     (HelpSource.Website, new[] { "web1", "web2", "paste" }),
                     (HelpSource.YouTube, new[] { "yt1", "yt2" }),
                     (HelpSource.Message, new[] { "msg1", "msg2" }),
                 })
        {
            vm.Help.ChooseCommand.Execute(source);
            foreach (var picture in pictures)
            {
                Snap($"12-help-{picture}");
                vm.Help.NextCommand.Execute(null);
            }
            vm.CurrentPage = Page.Help;
        }
        vm.Help.ChooseCommand.Execute(HelpSource.Website);
        vm.Help.CheckClipboard("https://www.example.com/video");
        Snap("13-help-worked");
        vm.Help.CheckClipboard("some text");
        Snap("14-help-not-a-link");

        vm.CurrentPage = Page.Download;
        vm.IsDragOver = true;
        Snap("15-drag-over");
        vm.IsDragOver = false;

        window.Close();
        File.Delete(existing);
        File.Delete(historyFile);
    }
}
