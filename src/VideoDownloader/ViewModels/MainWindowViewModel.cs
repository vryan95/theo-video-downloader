using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VideoDownloader.Localization;
using VideoDownloader.Models;
using VideoDownloader.Services;

namespace VideoDownloader.ViewModels;

public enum Page { Download, Queue, History, Help, Settings }

internal enum FooterState { None, CheckingApp, DownloadingAppUpdate, UpdatingTools, InstallingHelpers, Ready, ToolsFailed }

/// <summary>The window: sidebar navigation, the Download page, and the update footer.</summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly ToolManager _tools;
    private readonly AppUpdater _updater;
    private static Localizer L => Localizer.Instance;

    private FooterState _footerState;
    private double _footerPercent;
    private bool _addedNotice;
    private IUiServices? _ui;

    public MainWindowViewModel(SettingsService settings, ToolManager tools, AppUpdater updater,
        DownloadQueue queue, HistoryViewModel history, SettingsViewModel settingsPage)
    {
        _settings = settings;
        _tools = tools;
        _updater = updater;
        Queue = queue;
        History = history;
        SettingsPage = settingsPage;
        Help = new HelpViewModel();
        Help.GoToDownloadRequested += (_, link) =>
        {
            if (link is not null) Url = link;
            CurrentPage = Page.Download;
        };
        _kind = settings.Current.LastKind;
        _showFirstRunTip = !settings.Current.SeenCopyHelpTip;

        Queue.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(DownloadQueue.IsBusy))
            {
                OnPropertyChanged(nameof(ShowSidebarProgress));
                RefreshTexts();
            }
        };
        L.LanguageChanged += (_, _) => RefreshTexts();
        settings.Changed += (_, _) => RefreshTexts();
        RefreshTexts();
    }

    public DownloadQueue Queue { get; }
    public HistoryViewModel History { get; }
    public SettingsViewModel SettingsPage { get; }
    public HelpViewModel Help { get; }

    public IUiServices? Ui
    {
        get => _ui;
        set
        {
            _ui = value;
            SettingsPage.Ui = value;
        }
    }

    // ---------- Navigation ----------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDownloadPage), nameof(IsQueuePage), nameof(IsHistoryPage), nameof(IsHelpPage),
        nameof(IsSettingsPage), nameof(ShowSidebarProgress))]
    private Page _currentPage = Page.Download;

    public bool IsDownloadPage { get => CurrentPage == Page.Download; set { if (value) CurrentPage = Page.Download; } }
    public bool IsQueuePage { get => CurrentPage == Page.Queue; set { if (value) CurrentPage = Page.Queue; } }
    public bool IsHistoryPage { get => CurrentPage == Page.History; set { if (value) CurrentPage = Page.History; } }
    public bool IsHelpPage { get => CurrentPage == Page.Help; set { if (value) CurrentPage = Page.Help; } }
    public bool IsSettingsPage { get => CurrentPage == Page.Settings; set { if (value) CurrentPage = Page.Settings; } }

    /// <summary>"How do I copy a link?" next to the link box, and in the first-run tip: always starts at the beginning.</summary>
    [RelayCommand]
    private void OpenHelp()
    {
        DismissFirstRunTip();
        Help.Restart();
        CurrentPage = Page.Help;
    }

    // ---------- First-run tip ----------

    [ObservableProperty] private bool _showFirstRunTip;

    [RelayCommand]
    private void DismissFirstRunTip()
    {
        ShowFirstRunTip = false;
        if (_settings.Current.SeenCopyHelpTip) return;
        _settings.Current.SeenCopyHelpTip = true;
        _settings.Save();
    }

    // ---------- Window focus & drag and drop ----------

    /// <summary>
    /// The user switched back to the app. On the Help page: check whether they copied a link.
    /// On the Download page: fill in a copied link.
    /// </summary>
    public async Task OnWindowActivatedAsync()
    {
        if (Ui is null) return;
        if (CurrentPage == Page.Help)
            Help.CheckClipboard(await Ui.GetClipboardTextAsync());
        else
            await TryAutoFillFromClipboardAsync();
    }

    /// <summary>True while something is dragged over the window (shows "Drop the link here").</summary>
    [ObservableProperty] private bool _isDragOver;

    /// <summary>A link dropped on the window: fill it in and show the Download page.</summary>
    public bool AcceptDroppedText(string? text)
    {
        IsDragOver = false;
        var link = text?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault(l => !l.StartsWith('#') && NormalizeUrl(l) is not null);
        if (link is null) return false;
        Url = link;
        CurrentPage = Page.Download;
        return true;
    }

    /// <summary>The small progress panel in the sidebar; the Download page has its own, larger one.</summary>
    public bool ShowSidebarProgress => Queue.IsBusy && CurrentPage != Page.Download;

    partial void OnCurrentPageChanged(Page value)
    {
        if (value == Page.History) History.Refresh();
        if (value == Page.Settings) SettingsPage.RefreshAbout();
        if (value == Page.Download && Ui is not null) _ = TryAutoFillFromClipboardAsync();
    }

    [RelayCommand]
    private void GoToQueue() => CurrentPage = Page.Queue;

    // ---------- Download page ----------

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadCommand))]
    private string _url = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVideo), nameof(IsAudio))]
    private DownloadKind _kind;

    public bool IsVideo { get => Kind == DownloadKind.Video; set { if (value) Kind = DownloadKind.Video; } }
    public bool IsAudio { get => Kind == DownloadKind.Audio; set { if (value) Kind = DownloadKind.Audio; } }

    [ObservableProperty] private string _hintText = "";
    [ObservableProperty] private bool _hintIsWarning;
    [ObservableProperty] private bool _hintIsSuccess;
    [ObservableProperty] private string _savesToText = "";
    [ObservableProperty] private string _downloadButtonText = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadCommand))]
    private bool _toolsReady;

    partial void OnUrlChanged(string value)
    {
        if (value.Length > 0) _addedNotice = false;
        RefreshTexts();
    }

    partial void OnToolsReadyChanged(bool value)
    {
        Queue.CanStart = value;
        if (value) Queue.StartIfIdle();
        RefreshTexts();
    }

    partial void OnKindChanged(DownloadKind value)
    {
        _settings.Current.LastKind = value;
        _settings.Save(); // also refreshes "Saves to", which depends on the kind
    }

    private bool CanDownload() => ToolsReady && NormalizeUrl(Url) is not null;

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private void Download()
    {
        var url = NormalizeUrl(Url);
        if (url is null) return;

        var wasBusy = Queue.IsBusy;
        Queue.Enqueue(url, Kind);
        Url = "";
        _addedNotice = wasBusy;
        RefreshTexts();
    }

    [RelayCommand]
    private async Task PasteAsync()
    {
        if (Ui is null) return;
        var text = await Ui.GetClipboardTextAsync();
        if (!string.IsNullOrWhiteSpace(text))
            Url = text.Trim();
    }

    /// <summary>Called when the window gets focus: pre-fill a link the user just copied.</summary>
    public async Task TryAutoFillFromClipboardAsync()
    {
        if (Ui is null || CurrentPage != Page.Download || !string.IsNullOrWhiteSpace(Url)) return;
        var text = (await Ui.GetClipboardTextAsync())?.Trim();
        if (text is null || text.Contains('\n') || NormalizeUrl(text) is not { } url) return;

        // Don't offer a link again that is already downloading or waiting.
        if (Queue.Current?.Url == url || Queue.Waiting.Any(w => w.Url == url) || Queue.LastFinished?.Url == url) return;
        Url = text;
    }

    // Result card (last finished download)

    [RelayCommand]
    private void Play()
    {
        if (Queue.LastFinished is { Files.Count: > 0 } item) ShellLauncher.Open(item.Files[0]);
    }

    [RelayCommand]
    private void OpenFolder()
    {
        if (Queue.LastFinished is { Files.Count: > 0 } item) ShellLauncher.RevealInFolder(item.Files[0]);
        else OpenDownloadFolder();
    }

    [RelayCommand]
    private void OpenDownloadFolder() =>
        ShellLauncher.Open(_settings.Current.FolderFor(Kind));

    [RelayCommand]
    private void TryAgain()
    {
        if (Queue.LastFinished is not { } item) return;
        Queue.LastFinished = null;
        Queue.Enqueue(item.Url, item.Kind);
    }

    [RelayCommand]
    private async Task CopyDetailsAsync()
    {
        if (Ui is not null && Queue.LastFinished is { } item) await Ui.SetClipboardTextAsync(item.ErrorDetails);
    }

    // ---------- Startup & footer ----------

    [ObservableProperty] private string _footerText = "";
    [ObservableProperty] private bool _footerBusy;
    [ObservableProperty] private bool _showRestartNow;
    [ObservableProperty] private bool _showRetryTools;
    [ObservableProperty] private string _versionText = "";

    public async Task InitializeAsync()
    {
        await PrepareToolsAsync();
        if (_settings.Current.AutoUpdateApp)
            await CheckForAppUpdateAsync();
    }

    private async Task PrepareToolsAsync()
    {
        ShowRetryTools = false;
        var progress = new Progress<double>(p => SetFooter(_footerState, p));
        try
        {
            SetFooter(FooterState.UpdatingTools, 0);
            await _tools.EnsureYtDlpAsync(_settings.Current.AutoUpdateYtDlp, progress, CancellationToken.None);
        }
        catch
        {
            SetFooter(FooterState.ToolsFailed);
            ShowRetryTools = true;
            return;
        }

        SetFooter(FooterState.InstallingHelpers, 0);
        await _tools.EnsureJsRuntimeAsync(progress, CancellationToken.None);
        SetFooter(FooterState.InstallingHelpers, 0);
        await _tools.EnsureFfmpegAsync(progress, CancellationToken.None);

        ToolsReady = true;
        SetFooter(FooterState.Ready);
    }

    private async Task CheckForAppUpdateAsync()
    {
        try
        {
            SetFooter(FooterState.CheckingApp);
            ShowRestartNow = await _updater.CheckAndDownloadAsync(
                new Progress<double>(p => SetFooter(FooterState.DownloadingAppUpdate, p)), CancellationToken.None);
        }
        catch
        {
            // Offline or GitHub unreachable: try again next start.
        }
        SetFooter(FooterState.Ready);
    }

    [RelayCommand]
    private async Task RetryToolsAsync() => await PrepareToolsAsync();

    [RelayCommand]
    private void RestartNow()
    {
        if (Queue.IsEmpty) _updater.RestartNow();
    }

    private void SetFooter(FooterState state, double percent = 0)
    {
        _footerState = state;
        _footerPercent = percent;
        RefreshFooter();
    }

    private void RefreshFooter()
    {
        var pct = (int)Math.Round(_footerPercent * 100);
        FooterBusy = _footerState is FooterState.CheckingApp or FooterState.DownloadingAppUpdate
            or FooterState.UpdatingTools or FooterState.InstallingHelpers;
        FooterText = _footerState switch
        {
            FooterState.CheckingApp => L["Footer_CheckingApp"],
            FooterState.DownloadingAppUpdate => L.Format("Footer_DownloadingAppUpdate", pct),
            FooterState.UpdatingTools => L.Format("Footer_UpdatingTools", pct),
            FooterState.InstallingHelpers => L.Format("Footer_InstallingHelpers", pct),
            FooterState.ToolsFailed => L["Footer_ToolsFailed"],
            FooterState.Ready when _updater.UpdateReady => L.Format("Footer_UpdateReady", _updater.PendingVersion),
            FooterState.Ready => L["Footer_Ready"],
            _ => "",
        };
        VersionText = L.Format("Footer_Version", AppInfo.Version);
    }

    // ---------- Text ----------

    private void RefreshTexts()
    {
        var folder = _settings.Current.FolderFor(Kind);
        SavesToText = L.Format("Main_SavesTo", FriendlyFolderName(folder));
        DownloadButtonText = Queue.IsBusy ? L["Main_AddToQueue"] : L["Main_Download"];

        HintIsSuccess = false;
        if (_addedNotice && string.IsNullOrWhiteSpace(Url))
        {
            SetHint(L["Main_AddedToQueue"], false);
            HintIsSuccess = true;
        }
        else if (string.IsNullOrWhiteSpace(Url))
            SetHint(ToolsReady ? L["Main_EnterLinkFirst"] : L["Main_WaitForTools"], false);
        else if (NormalizeUrl(Url) is null)
            SetHint(L["Main_InvalidLink"], true);
        else
            SetHint(ToolsReady ? "" : L["Main_WaitForTools"], false);

        RefreshFooter();
    }

    private void SetHint(string text, bool warning)
    {
        HintText = text;
        HintIsWarning = warning;
    }

    private static string FriendlyFolderName(string folder)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (folder.StartsWith(home, StringComparison.Ordinal) && folder.Length > home.Length)
            return folder[(home.Length + 1)..];
        return folder;
    }

    /// <summary>Accepts full links and bare ones like "youtube.com/watch?v=…"; returns null for non-links.</summary>
    internal static string? NormalizeUrl(string? text)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text) || text.Any(char.IsWhiteSpace)) return null;
        if (!text.Contains("://", StringComparison.Ordinal)) text = "https://" + text;
        return Uri.TryCreate(text, UriKind.Absolute, out var uri)
               && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
               && uri.Host.Contains('.')
            ? uri.ToString()
            : null;
    }
}
