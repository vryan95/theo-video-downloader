using CommunityToolkit.Mvvm.ComponentModel;
using VideoDownloader.Localization;
using VideoDownloader.Models;
using VideoDownloader.Services;

namespace VideoDownloader.ViewModels;

public enum QueueItemStatus { Waiting, Downloading, Done, Failed }

/// <summary>One link in the waiting list, and its progress once it runs.</summary>
public sealed partial class QueueItem : ObservableObject
{
    private static Localizer L => Localizer.Instance;
    private DownloadProgress? _progress;

    public QueueItem(string url, DownloadKind kind)
    {
        Url = url;
        Kind = kind;
        RefreshTexts();
    }

    public string Url { get; }
    public DownloadKind Kind { get; }
    public bool IsAudio => Kind == DownloadKind.Audio;
    public CancellationTokenSource Cancellation { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayTitle))]
    private string? _title;

    public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? Url : Title!;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWaiting), nameof(IsDownloading), nameof(IsDone), nameof(IsFailed))]
    private QueueItemStatus _status;

    public bool IsWaiting => Status == QueueItemStatus.Waiting;
    public bool IsDownloading => Status == QueueItemStatus.Downloading;
    public bool IsDone => Status == QueueItemStatus.Done;
    public bool IsFailed => Status == QueueItemStatus.Failed;

    [ObservableProperty] private double _progressValue;
    [ObservableProperty] private bool _progressIndeterminate = true;
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private string _progressDetailText = "";
    [ObservableProperty] private IReadOnlyList<string> _files = [];
    [ObservableProperty] private string _doneText = "";
    [ObservableProperty] private string _kindText = "";
    [ObservableProperty] private string _errorMessage = "";
    [ObservableProperty] private string _errorDetails = "";

    public string? ErrorKey { get; private set; }

    public void Report(DownloadProgress p)
    {
        _progress = p;
        if (!string.IsNullOrWhiteSpace(p.Title)) Title = p.Title;
        RefreshTexts();
    }

    public void MarkDone(IReadOnlyList<string> files)
    {
        Files = files;
        Status = QueueItemStatus.Done;
        RefreshTexts();
    }

    public void MarkFailed(string key, string details)
    {
        ErrorKey = key;
        ErrorDetails = details.Trim();
        Status = QueueItemStatus.Failed;
        RefreshTexts();
    }

    public void RefreshTexts()
    {
        KindText = Kind == DownloadKind.Audio ? L["Main_Audio"] : L["Main_Video"];
        DoneText = Files.Count switch
        {
            0 => "",
            1 => Path.GetFileName(Files[0]),
            var n => L.Format("Done_ManyFiles", n),
        };
        if (ErrorKey is not null) ErrorMessage = L[ErrorKey];

        if (Status == QueueItemStatus.Waiting)
        {
            StatusText = L["Queue_Waiting"];
            return;
        }

        if (_progress is not { } p) return;
        switch (p.Stage)
        {
            case DownloadStage.Preparing:
                StatusText = L["Status_Preparing"];
                ProgressIndeterminate = true;
                ProgressDetailText = "";
                break;
            case DownloadStage.Processing:
                StatusText = L["Status_Processing"];
                ProgressIndeterminate = true;
                ProgressValue = 100;
                ProgressDetailText = "";
                break;
            default:
                StatusText = p.ItemCount > 1
                    ? $"{L["Status_Downloading"]}  {L.Format("Status_Item", p.ItemIndex, p.ItemCount)}"
                    : L["Status_Downloading"];
                ProgressIndeterminate = p.Fraction is null;
                ProgressValue = (p.Fraction ?? 0) * 100;
                var percent = L.Format("Status_Percent", (int)Math.Floor(ProgressValue));
                var eta = FormatEta(p.Eta);
                ProgressDetailText = eta is null ? percent : $"{percent}  ·  {eta}";
                break;
        }
    }

    private static string? FormatEta(TimeSpan? eta)
    {
        if (eta is not { } t) return null;
        return t.TotalSeconds switch
        {
            < 60 => L["Eta_LessThanMinute"],
            < 90 => L["Eta_AboutOneMinute"],
            < 3600 => L.Format("Eta_Minutes", (int)Math.Round(t.TotalMinutes)),
            _ => L["Eta_MoreThanHour"],
        };
    }
}
