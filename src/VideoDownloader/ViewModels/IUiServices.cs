namespace VideoDownloader.ViewModels;

/// <summary>Things only a window can do, provided to view models by the view.</summary>
public interface IUiServices
{
    Task<string?> GetClipboardTextAsync();
    Task SetClipboardTextAsync(string text);
    Task<string?> PickFolderAsync(string? startFolder);
}
