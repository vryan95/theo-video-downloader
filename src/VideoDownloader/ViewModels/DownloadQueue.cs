using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VideoDownloader.Localization;
using VideoDownloader.Models;
using VideoDownloader.Services;

namespace VideoDownloader.ViewModels;

/// <summary>
/// Downloads links one after another. New links wait in <see cref="Waiting"/>;
/// the one running is <see cref="Current"/>; the last one to finish is <see cref="LastFinished"/>.
/// </summary>
public sealed partial class DownloadQueue : ObservableObject
{
    private readonly DownloadService _downloads;
    private readonly SettingsService _settings;
    private readonly HistoryService _history;
    private bool _running;

    public DownloadQueue(DownloadService downloads, SettingsService settings, HistoryService history)
    {
        _downloads = downloads;
        _settings = settings;
        _history = history;
        Waiting.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(WaitingCount));
            OnPropertyChanged(nameof(HasWaiting));
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(WaitingCountText));
        };
        Localizer.Instance.LanguageChanged += (_, _) =>
        {
            Current?.RefreshTexts();
            LastFinished?.RefreshTexts();
            foreach (var item in Waiting) item.RefreshTexts();
            OnPropertyChanged(nameof(WaitingCountText));
        };
    }

    public ObservableCollection<QueueItem> Waiting { get; } = [];

    public int WaitingCount => Waiting.Count;
    public bool HasWaiting => Waiting.Count > 0;
    public bool IsEmpty => Current is null && Waiting.Count == 0;
    public string WaitingCountText => Localizer.Instance.Format("Queue_CountWaiting", Waiting.Count);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy), nameof(IsEmpty), nameof(ShowDoneCard), nameof(ShowErrorCard))]
    private QueueItem? _current;

    public bool IsBusy => Current is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDoneCard), nameof(ShowErrorCard))]
    private QueueItem? _lastFinished;

    /// <summary>Result of the last download, shown on the Download page until the next one starts.</summary>
    public bool ShowDoneCard => Current is null && LastFinished is { IsDone: true };
    public bool ShowErrorCard => Current is null && LastFinished is { IsFailed: true };

    /// <summary>Set when helper programs are ready; downloads wait until then.</summary>
    public bool CanStart { get; set; }

    public event EventHandler<QueueItem>? ItemFinished;

    public QueueItem Enqueue(string url, DownloadKind kind)
    {
        var item = new QueueItem(url, kind);
        Waiting.Add(item);
        StartIfIdle();
        return item;
    }

    public void StartIfIdle()
    {
        if (!_running && CanStart && Waiting.Count > 0)
            _ = RunAsync();
    }

    [RelayCommand]
    private void Remove(QueueItem? item)
    {
        if (item is not null) Waiting.Remove(item);
    }

    [RelayCommand]
    public void CancelCurrent() => Current?.Cancellation.Cancel();

    /// <summary>Stops the running download and empties the list (used when the app closes).</summary>
    public void CancelAll()
    {
        Waiting.Clear();
        CancelCurrent();
    }

    [RelayCommand]
    private void DismissLastFinished() => LastFinished = null;

    private async Task RunAsync()
    {
        _running = true;
        try
        {
            while (Waiting.Count > 0)
            {
                var item = Waiting[0];
                Waiting.RemoveAt(0);
                LastFinished = null;
                item.Status = QueueItemStatus.Downloading;
                item.Report(new DownloadProgress(DownloadStage.Preparing));
                Current = item;

                var cancelled = false;
                try
                {
                    var result = await _downloads.DownloadAsync(item.Url, item.Kind, _settings.Current,
                        Localizer.Instance.CurrentCode, new Progress<DownloadProgress>(item.Report),
                        item.Cancellation.Token);
                    item.MarkDone(result.Files);
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                }
                catch (DownloadException ex)
                {
                    item.MarkFailed(ex.MessageKey, ex.Details);
                }
                catch (Exception ex)
                {
                    item.MarkFailed("Error_Generic", ex.ToString());
                }

                Current = null;
                if (cancelled) continue;

                LastFinished = item;
                _history.Add(new HistoryEntry
                {
                    Url = item.Url,
                    Title = item.Title,
                    Kind = item.Kind,
                    Files = item.Files.ToList(),
                    Succeeded = item.IsDone,
                    ErrorKey = item.ErrorKey,
                    FinishedAt = DateTimeOffset.Now,
                });
                ItemFinished?.Invoke(this, item);
            }
        }
        finally
        {
            _running = false;
        }
    }
}
