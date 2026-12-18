using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using VideoDownloader.Services.Notifications;
using VideoDownloader.Localization;
using VideoDownloader.Services;
using VideoDownloader.ViewModels;
using VideoDownloader.Views;

namespace VideoDownloader;

public partial class App : Application
{
    public SettingsService Settings { get; } = new();
    public ToolManager Tools { get; } = new();
    public AppUpdater Updater { get; } = new();
    public HistoryService History { get; } = new();
    public INotifier Notifier { get; } = Services.Notifications.Notifier.Create();

    public static new App Current => (App)Application.Current!;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <summary>Applies the Appearance setting; "System" follows the operating system, also when it changes.</summary>
    public void ApplyTheme() => RequestedThemeVariant = Settings.Current.Theme switch
    {
        Models.AppTheme.Light => Avalonia.Styling.ThemeVariant.Light,
        Models.AppTheme.Dark => Avalonia.Styling.ThemeVariant.Dark,
        _ => Avalonia.Styling.ThemeVariant.Default,
    };

    public override void OnFrameworkInitializationCompleted()
    {
        Settings.Load();
        Localizer.Instance.SetLanguage(Settings.Current.Language);
        ApplyTheme();
        Settings.Changed += (_, _) => ApplyTheme();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            History.Load();
            var queue = new DownloadQueue(new DownloadService(Tools), Settings, History);
            var vm = new MainWindowViewModel(Settings, Tools, Updater, queue,
                new HistoryViewModel(History, queue), new SettingsViewModel(Settings, Tools));
            var window = new MainWindow(Settings) { DataContext = vm };
            desktop.MainWindow = window;

            // A finished download while the user is in another program: show a system notification.
            // Clicking it opens the file manager with the file selected.
            queue.ItemFinished += (_, item) =>
            {
                if (!item.IsDone || item.Files.Count == 0 || !Settings.Current.ShowNotifications) return;
                if (window.IsActive && window.WindowState != WindowState.Minimized) return;
                Notifier.Show(Localizer.Instance["Done_Title"], item.DoneText, item.Files[0]);
            };
            Notifier.Clicked += (_, file) => Dispatcher.UIThread.Post(() => ShellLauncher.RevealInFolder(file));
            desktop.Exit += (_, _) => Updater.ApplyOnExit();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
