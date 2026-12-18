using System.Diagnostics;
using VideoDownloader.Services.Notifications;

namespace VideoDownloader.Tests;

/// <summary>
/// Talks to the real Linux desktop (notification service, file manager). Run with RUN_DESKTOP=1.
/// </summary>
public class DesktopTests
{
    private static void SkipUnlessDesktop() =>
        Assert.SkipUnless(OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("RUN_DESKTOP") == "1", "Set RUN_DESKTOP=1 on Linux");

    [Fact]
    public async Task Notification_click_reports_the_file()
    {
        SkipUnlessDesktop();
        var notifier = new FreeDesktopNotifier();
        var clicked = new TaskCompletionSource<string>();
        notifier.Clicked += (_, file) => clicked.TrySetResult(file);

        var id = await notifier.ShowAsync("Download complete!", "Test notification from VideoDownloader tests", "/tmp/test-file.mp4");
        Assert.NotNull(id);

        // Pretend the user clicked it: emit the signal the notification service would send.
        Run("busctl", "--user", "emit", "/org/freedesktop/Notifications", "org.freedesktop.Notifications",
            "ActionInvoked", "us", id.Value.ToString(), "default");

        Assert.Equal("/tmp/test-file.mp4", await clicked.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

        Run("busctl", "--user", "call", "org.freedesktop.Notifications", "/org/freedesktop/Notifications",
            "org.freedesktop.Notifications", "CloseNotification", "u", id.Value.ToString());
    }

    private static void Run(string exe, params string[] args)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, args) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }
}
