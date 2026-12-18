using System.Collections.ObjectModel;
using System.Collections.Specialized;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VideoDownloader.Localization;
using VideoDownloader.Models;
using VideoDownloader.Services;

namespace VideoDownloader.ViewModels;

/// <summary>A history entry prepared for display.</summary>
public sealed partial class HistoryItemViewModel : ObservableObject
{
    public HistoryItemViewModel(HistoryEntry entry)
    {
        Entry = entry;
        Refresh();
    }

    public HistoryEntry Entry { get; }
    public string DisplayTitle => string.IsNullOrWhiteSpace(Entry.Title) ? Entry.Url : Entry.Title!;
    public bool Succeeded => Entry.Succeeded;
    public bool Failed => !Entry.Succeeded;
    public bool IsAudio => Entry.Kind == DownloadKind.Audio;

    /// <summary>The file may have been moved or deleted since.</summary>
    public bool FileExists => Entry.Files.Count > 0 && File.Exists(Entry.Files[0]);

    [ObservableProperty] private string _detailText = "";

    public void Refresh()
    {
        var L = Localizer.Instance;
        var when = Entry.FinishedAt.ToLocalTime().ToString("g", L.Culture);
        var kind = Entry.Kind == DownloadKind.Audio ? L["Main_Audio"] : L["Main_Video"];
        var outcome = Entry.Succeeded
            ? (FileExists ? "" : L["History_FileGone"])
            : L["History_Failed"];
        DetailText = string.Join("  ·  ", new[] { when, kind, outcome }.Where(s => s.Length > 0));
        OnPropertyChanged(nameof(FileExists));
    }
}

public sealed partial class HistoryViewModel : ObservableObject
{
    private readonly HistoryService _history;
    private readonly DownloadQueue _queue;

    public HistoryViewModel(HistoryService history, DownloadQueue queue)
    {
        _history = history;
        _queue = queue;
        Rebuild();
        history.Entries.CollectionChanged += (_, _) => Rebuild();
        Localizer.Instance.LanguageChanged += (_, _) => Refresh();
    }

    public ObservableCollection<HistoryItemViewModel> Items { get; } = [];

    public bool IsEmpty => Items.Count == 0;
    public bool HasItems => Items.Count > 0;

    private void Rebuild()
    {
        Items.Clear();
        foreach (var e in _history.Entries) Items.Add(new HistoryItemViewModel(e));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasItems));
    }

    /// <summary>Re-checks whether files still exist; call when the page is shown.</summary>
    public void Refresh()
    {
        foreach (var item in Items) item.Refresh();
    }

    [RelayCommand]
    private void Play(HistoryItemViewModel? item)
    {
        if (item is { FileExists: true }) ShellLauncher.Open(item.Entry.Files[0]);
    }

    [RelayCommand]
    private void OpenFolder(HistoryItemViewModel? item)
    {
        if (item is null) return;
        if (item.FileExists) ShellLauncher.RevealInFolder(item.Entry.Files[0]);
        else if (item.Entry.Files.Count > 0 && Path.GetDirectoryName(item.Entry.Files[0]) is { } dir && Directory.Exists(dir))
            ShellLauncher.Open(dir);
    }

    [RelayCommand]
    private void DownloadAgain(HistoryItemViewModel? item)
    {
        if (item is null) return;
        // Stay on this page; the sidebar shows the progress.
        _queue.Enqueue(item.Entry.Url, item.Entry.Kind);
    }

    [RelayCommand]
    private void Remove(HistoryItemViewModel? item)
    {
        if (item is not null) _history.Remove(item.Entry);
    }

    /// <summary>"Clear history" first asks for confirmation inline (no pop-up).</summary>
    [ObservableProperty] private bool _confirmingClear;

    [RelayCommand]
    private void AskClear() => ConfirmingClear = true;

    [RelayCommand]
    private void CancelClear() => ConfirmingClear = false;

    [RelayCommand]
    private void ConfirmClear()
    {
        ConfirmingClear = false;
        _history.Clear();
    }
}
