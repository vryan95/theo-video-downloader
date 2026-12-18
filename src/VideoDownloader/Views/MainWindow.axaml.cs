using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using VideoDownloader.Models;
using VideoDownloader.Services;
using VideoDownloader.ViewModels;

namespace VideoDownloader.Views;

public partial class MainWindow : Window, IUiServices
{
    private readonly SettingsService _settings;
    private double _scale = 1;

    public MainWindow() : this(new SettingsService()) { } // designer

    public MainWindow(SettingsService settings)
    {
        _settings = settings;
        InitializeComponent();

        _settings.Changed += (_, _) => ApplyTextSize();
        ApplyTextSize();

        Opened += async (_, _) =>
        {
            this.FindDescendantOfType<DownloadView>()?.FindControl<TextBox>("UrlBox")?.Focus();
            if (ViewModel is { } vm)
            {
                vm.Ui = this;
                await vm.TryAutoFillFromClipboardAsync();
                await vm.InitializeAsync();
            }
        };
        Activated += async (_, _) =>
        {
            if (ViewModel is { } vm) await vm.OnWindowActivatedAsync();
        };

        // Drag a link (or the browser's address bar) onto the window.
        AddHandler(DragDrop.DragEnterEvent, (_, e) =>
        {
            if (ViewModel is { } vm && e.DataTransfer.Contains(DataFormat.Text)) vm.IsDragOver = true;
        });
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            e.DragEffects = e.DataTransfer.Contains(DataFormat.Text) ? DragDropEffects.Copy | DragDropEffects.Link : DragDropEffects.None;
        });
        AddHandler(DragDrop.DragLeaveEvent, (_, _) =>
        {
            if (ViewModel is { } vm) vm.IsDragOver = false;
        });
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (ViewModel is { } vm) vm.AcceptDroppedText(e.DataTransfer.TryGetText());
        });
        Closing += (_, _) => ViewModel?.Queue.CancelAll();
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    public static double ScaleFor(TextSize size) => size switch
    {
        TextSize.Large => 1.2,
        TextSize.ExtraLarge => 1.4,
        _ => 1.0,
    };

    private void ApplyTextSize()
    {
        var scale = ScaleFor(_settings.Current.TextSize);
        if (Math.Abs(scale - _scale) < 0.01 && ScaleHost.LayoutTransform is not null) return;

        ScaleHost.LayoutTransform = new ScaleTransform(scale, scale);

        // Grow the window with the content, but never beyond the screen.
        var area = Screens.ScreenFromWindow(this)?.WorkingArea.Size.ToSize(Screens.Primary?.Scaling ?? 1);
        var width = Width / _scale * scale;
        var height = Height / _scale * scale;
        if (area is { } a)
        {
            width = Math.Min(width, a.Width - 40);
            height = Math.Min(height, a.Height - 40);
        }
        Width = width;
        Height = height;
        _scale = scale;
    }

    // ----- IUiServices -----

    public async Task<string?> GetClipboardTextAsync()
    {
        try
        {
            return Clipboard is { } cb ? await cb.TryGetTextAsync() : null;
        }
        catch
        {
            return null;
        }
    }

    public async Task SetClipboardTextAsync(string text)
    {
        if (Clipboard is { } cb) await cb.SetTextAsync(text);
    }

    public async Task<string?> PickFolderAsync(string? startFolder)
    {
        var options = new FolderPickerOpenOptions { AllowMultiple = false };
        if (!string.IsNullOrEmpty(startFolder))
            options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(startFolder);

        var result = await StorageProvider.OpenFolderPickerAsync(options);
        return result.Count > 0 ? result[0].TryGetLocalPath() : null;
    }
}
