namespace VideoDownloader.Services.Notifications;

/// <summary>Operating-system notification ("toast") that reports a finished download.</summary>
public interface INotifier
{
    /// <summary>Raised when the user clicks the notification; carries the file to show.</summary>
    event EventHandler<string>? Clicked;

    void Show(string title, string body, string file);
}

/// <summary>Used where no notification system is available (or not yet supported, e.g. macOS).</summary>
public sealed class NullNotifier : INotifier
{
    public event EventHandler<string>? Clicked { add { } remove { } }
    public void Show(string title, string body, string file) { }
}

public static class Notifier
{
    public static INotifier Create()
    {
#if WINDOWS
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
            return new WindowsNotifier();
#endif
        if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
            return new FreeDesktopNotifier();
        return new NullNotifier();
    }
}
