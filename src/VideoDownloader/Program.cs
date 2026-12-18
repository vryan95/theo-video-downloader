using Avalonia;
using Velopack;

namespace VideoDownloader;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Must run first: handles Velopack install/update hooks and applies pending updates.
        VelopackApp.Build()
#if WINDOWS
            .OnBeforeUninstallFastCallback(_ => Services.Notifications.WindowsNotifier.Uninstall())
#endif
            .Run();

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Also used by the visual designer.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
