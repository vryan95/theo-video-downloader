namespace VideoDownloader.Models;

public sealed class HistoryEntry
{
    public string Url { get; set; } = "";
    public string? Title { get; set; }
    public DownloadKind Kind { get; set; }
    public List<string> Files { get; set; } = [];
    public bool Succeeded { get; set; }

    /// <summary>Language key of the friendly error message, for failed downloads.</summary>
    public string? ErrorKey { get; set; }

    public DateTimeOffset FinishedAt { get; set; }
}
