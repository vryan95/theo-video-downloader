using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VideoDownloader.Localization;
using VideoDownloader.Models;
using VideoDownloader.Services;

namespace VideoDownloader.ViewModels;

/// <summary>A choice in a drop-down whose label follows the current language.</summary>
public sealed class Choice<T> : ObservableObject
{
    private readonly string? _key;
    private readonly string? _fixedLabel;

    public Choice(T value, string? key = null, string? fixedLabel = null)
    {
        Value = value;
        _key = key;
        _fixedLabel = fixedLabel;
        Localizer.Instance.LanguageChanged += (_, _) => OnPropertyChanged(nameof(Label));
    }

    public T Value { get; }
    public string Label => _fixedLabel ?? Localizer.Instance[_key!];
    public override string ToString() => Label;
}

/// <summary>Every change is saved and applied immediately: no "Save" button to forget.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly SettingsService _service;
    private readonly ToolManager _tools;
    private bool _loading;
    private static Localizer L => Localizer.Instance;

    public SettingsViewModel(SettingsService service, ToolManager tools)
    {
        _service = service;
        _tools = tools;

        Languages =
        [
            new Choice<string?>(null, "Settings_LanguageSystem"),
            .. Localizer.Available.Select(l => new Choice<string?>(l.Code, fixedLabel: l.NativeName)),
        ];
        L.LanguageChanged += (_, _) => RefreshAbout();
        LoadFromSettings();
    }

    public IUiServices? Ui { get; set; }

    public IReadOnlyList<Choice<string?>> Languages { get; }

    public IReadOnlyList<Choice<TextSize>> TextSizes { get; } =
    [
        new(Models.TextSize.Normal, "TextSize_Normal"),
        new(Models.TextSize.Large, "TextSize_Large"),
        new(Models.TextSize.ExtraLarge, "TextSize_ExtraLarge"),
    ];

    public IReadOnlyList<Choice<AppTheme>> Themes { get; } =
    [
        new(AppTheme.System, "Theme_System"),
        new(AppTheme.Light, "Theme_Light"),
        new(AppTheme.Dark, "Theme_Dark"),
    ];

    public IReadOnlyList<Choice<VideoQuality>> Qualities { get; } =
    [
        new(VideoQuality.Best, "Quality_Best"),
        new(VideoQuality.P1080, "Quality_1080"),
        new(VideoQuality.P720, "Quality_720"),
        new(VideoQuality.P480, "Quality_480"),
    ];

    public IReadOnlyList<Choice<VideoContainer>> Containers { get; } =
    [
        new(VideoContainer.Mp4, "Container_Mp4"),
        new(VideoContainer.Mkv, "Container_Mkv"),
    ];

    public IReadOnlyList<Choice<AudioFormat>> AudioFormats { get; } =
    [
        new(Models.AudioFormat.Mp3, "Audio_Mp3"),
        new(Models.AudioFormat.M4a, "Audio_M4a"),
        new(Models.AudioFormat.Opus, "Audio_Opus"),
        new(Models.AudioFormat.Wav, "Audio_Wav"),
    ];

    [ObservableProperty] private Choice<string?>? _language;
    [ObservableProperty] private Choice<TextSize>? _textSize;
    [ObservableProperty] private Choice<AppTheme>? _theme;
    [ObservableProperty] private string _videoFolder = "";
    [ObservableProperty] private string _audioFolder = "";
    [ObservableProperty] private Choice<VideoQuality>? _quality;
    [ObservableProperty] private Choice<VideoContainer>? _container;
    [ObservableProperty] private bool _preferCompatibleVideo;
    [ObservableProperty] private bool _downloadSubtitles;
    [ObservableProperty] private Choice<AudioFormat>? _audioFormat;
    [ObservableProperty] private bool _embedThumbnail;
    [ObservableProperty] private bool _showNotifications;
    [ObservableProperty] private bool _downloadPlaylists;
    [ObservableProperty] private bool _autoUpdateApp;
    [ObservableProperty] private bool _autoUpdateYtDlp;
    [ObservableProperty] private string _extraArguments = "";

    [ObservableProperty] private string _appVersion = "";
    [ObservableProperty] private string _ytDlpVersion = "";
    [ObservableProperty] private string _ffmpegStatus = "";
    [ObservableProperty] private string _jsRuntimeStatus = "";
    [ObservableProperty] private bool _ffmpegMissing;

    public bool IsMp4 => Container?.Value == VideoContainer.Mp4;

    private void LoadFromSettings()
    {
        _loading = true;
        var s = _service.Current;
        Language = Languages.FirstOrDefault(l => l.Value == s.Language) ?? Languages[0];
        TextSize = TextSizes.First(t => t.Value == s.TextSize);
        Theme = Themes.First(t => t.Value == s.Theme);
        VideoFolder = s.VideoFolder ?? AppPaths.DefaultVideoFolder;
        AudioFolder = s.AudioFolder ?? AppPaths.DefaultAudioFolder;
        Quality = Qualities.First(q => q.Value == s.VideoQuality);
        Container = Containers.First(c => c.Value == s.VideoContainer);
        PreferCompatibleVideo = s.PreferCompatibleVideo;
        DownloadSubtitles = s.DownloadSubtitles;
        AudioFormat = AudioFormats.First(a => a.Value == s.AudioFormat);
        EmbedThumbnail = s.EmbedThumbnail;
        ShowNotifications = s.ShowNotifications;
        DownloadPlaylists = s.DownloadPlaylists;
        AutoUpdateApp = s.AutoUpdateApp;
        AutoUpdateYtDlp = s.AutoUpdateYtDlp;
        ExtraArguments = s.ExtraArguments ?? "";
        _loading = false;
        RefreshAbout();
    }

    public void RefreshAbout()
    {
        AppVersion = AppInfo.Version;
        YtDlpVersion = _tools.YtDlpPath is null ? L["Settings_NotFound"] : _tools.YtDlpVersion ?? L["Settings_Unknown"];
        FfmpegMissing = _tools.FfmpegPath is null;
        FfmpegStatus = _tools.FfmpegPath ?? L["Settings_NotFound"];
        JsRuntimeStatus = _tools.JsRuntime is { } js ? $"{js.Name} ({js.Path})" : L["Settings_NotFound"];
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_loading) return;

        var s = _service.Current;
        switch (e.PropertyName)
        {
            case nameof(Language):
                s.Language = Language?.Value;
                L.SetLanguage(s.Language);
                break;
            case nameof(TextSize): s.TextSize = TextSize?.Value ?? Models.TextSize.Normal; break;
            case nameof(Theme): s.Theme = Theme?.Value ?? AppTheme.System; break;
            case nameof(VideoFolder): s.VideoFolder = VideoFolder; break;
            case nameof(AudioFolder): s.AudioFolder = AudioFolder; break;
            case nameof(Quality): s.VideoQuality = Quality?.Value ?? VideoQuality.P1080; break;
            case nameof(Container):
                s.VideoContainer = Container?.Value ?? VideoContainer.Mp4;
                OnPropertyChanged(nameof(IsMp4));
                break;
            case nameof(PreferCompatibleVideo): s.PreferCompatibleVideo = PreferCompatibleVideo; break;
            case nameof(DownloadSubtitles): s.DownloadSubtitles = DownloadSubtitles; break;
            case nameof(AudioFormat): s.AudioFormat = AudioFormat?.Value ?? Models.AudioFormat.Mp3; break;
            case nameof(EmbedThumbnail): s.EmbedThumbnail = EmbedThumbnail; break;
            case nameof(ShowNotifications): s.ShowNotifications = ShowNotifications; break;
            case nameof(DownloadPlaylists): s.DownloadPlaylists = DownloadPlaylists; break;
            case nameof(AutoUpdateApp): s.AutoUpdateApp = AutoUpdateApp; break;
            case nameof(AutoUpdateYtDlp): s.AutoUpdateYtDlp = AutoUpdateYtDlp; break;
            case nameof(ExtraArguments): s.ExtraArguments = string.IsNullOrWhiteSpace(ExtraArguments) ? null : ExtraArguments; break;
            default: return;
        }
        _service.Save();
    }

    [RelayCommand]
    private async Task BrowseVideoFolderAsync()
    {
        if (Ui is not null && await Ui.PickFolderAsync(VideoFolder) is { Length: > 0 } folder)
            VideoFolder = folder;
    }

    [RelayCommand]
    private async Task BrowseAudioFolderAsync()
    {
        if (Ui is not null && await Ui.PickFolderAsync(AudioFolder) is { Length: > 0 } folder)
            AudioFolder = folder;
    }

    [RelayCommand]
    private void OpenDataFolder() => ShellLauncher.Open(AppPaths.DataDir);

    [RelayCommand]
    private void ResetDefaults()
    {
        var language = _service.Current.Language;
        var fresh = new AppSettings
        {
            Language = language,
            VideoFolder = AppPaths.DefaultVideoFolder,
            AudioFolder = AppPaths.DefaultAudioFolder,
        };
        CopyInto(fresh, _service.Current);
        _service.Save();
        LoadFromSettings();
    }

    private static void CopyInto(AppSettings from, AppSettings to)
    {
        foreach (var prop in typeof(AppSettings).GetProperties())
            prop.SetValue(to, prop.GetValue(from));
    }
}
