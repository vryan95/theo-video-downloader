using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VideoDownloader.Localization;

namespace VideoDownloader.ViewModels;

public enum HelpSource { None, Website, YouTube, Message }

public enum ClipboardCheck { None, Worked, NotALink }

/// <summary>
/// "How do I copy a link?": pick where the video is, then follow one step per screen.
/// While the help is open, the app checks what was copied each time the user comes back.
/// </summary>
public sealed partial class HelpViewModel : ObservableObject
{
    private static Localizer L => Localizer.Instance;

    // Step = (title key, text key, illustration name). The last step is the same everywhere.
    private static readonly Dictionary<HelpSource, (string Title, string Text, string Picture)[]> Steps = new()
    {
        [HelpSource.Website] =
        [
            ("Help_Web1_Title", "Help_Web1_Text", "Web1"),
            ("Help_Web2_Title", "Help_Web2_Text", "Web2"),
            ("Help_Paste_Title", "Help_Paste_Text", "Paste"),
        ],
        [HelpSource.YouTube] =
        [
            ("Help_Yt1_Title", "Help_Yt1_Text", "Yt1"),
            ("Help_Yt2_Title", "Help_Yt2_Text", "Yt2"),
            ("Help_Paste_Title", "Help_Paste_Text", "Paste"),
        ],
        [HelpSource.Message] =
        [
            ("Help_Msg1_Title", "Help_Msg1_Text", "Msg1"),
            ("Help_Msg2_Title", "Help_Msg2_Text", "Msg2"),
            ("Help_Paste_Title", "Help_Paste_Text", "Paste"),
        ],
    };

    public HelpViewModel()
    {
        L.LanguageChanged += (_, _) => Refresh();
        Refresh();
    }

    /// <summary>Raised by "Use this link" (with the link) and "Go to Download" (null).</summary>
    public event EventHandler<string?>? GoToDownloadRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChooser), nameof(IsSteps), nameof(CheckNotALink))]
    private HelpSource _source;

    [ObservableProperty] private int _stepIndex;

    public bool IsChooser => Source == HelpSource.None;
    public bool IsSteps => Source != HelpSource.None;

    [ObservableProperty] private string _stepTitle = "";
    [ObservableProperty] private string _stepText = "";
    [ObservableProperty] private string _stepOfText = "";
    [ObservableProperty] private string _nextText = "";
    [ObservableProperty] private string _picture = "";

    /// <summary>"Ctrl" on Windows/Linux, "⌘ Cmd" on a Mac.</summary>
    public string ModifierKey => OperatingSystem.IsMacOS() ? "⌘ Cmd" : "Ctrl";

    // ----- "Did it work?" -----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CheckWorked), nameof(CheckNotALink), nameof(CheckWaiting))]
    private ClipboardCheck _check;

    [ObservableProperty] private string? _detectedLink;

    public bool CheckWorked => Check == ClipboardCheck.Worked;
    public bool CheckNotALink => Check == ClipboardCheck.NotALink && IsSteps;
    public bool CheckWaiting => Check == ClipboardCheck.None;

    /// <summary>Called when the user switches back to the app while the help is open.</summary>
    public void CheckClipboard(string? text)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text)) return;

        if (!text.Contains('\n') && MainWindowViewModel.NormalizeUrl(text) is { } url)
        {
            DetectedLink = url;
            Check = ClipboardCheck.Worked;
        }
        else
        {
            DetectedLink = null;
            Check = ClipboardCheck.NotALink;
        }
    }

    // ----- Navigation -----

    /// <summary>Back to the first question; used when the help is opened from the Download page.</summary>
    public void Restart()
    {
        Source = HelpSource.None;
        StepIndex = 0;
        Check = ClipboardCheck.None;
        DetectedLink = null;
        Refresh();
    }

    [RelayCommand]
    private void Choose(HelpSource source)
    {
        Source = source;
        StepIndex = 0;
        Refresh();
    }

    [RelayCommand]
    private void Next()
    {
        if (StepIndex < Steps[Source].Length - 1)
        {
            StepIndex++;
            Refresh();
        }
        else
        {
            GoToDownloadRequested?.Invoke(this, null);
        }
    }

    [RelayCommand]
    private void Back()
    {
        if (StepIndex > 0) StepIndex--;
        else Source = HelpSource.None;
        Refresh();
    }

    [RelayCommand]
    private void StartOver() => Restart();

    [RelayCommand]
    private void UseLink()
    {
        if (DetectedLink is { } link) GoToDownloadRequested?.Invoke(this, link);
    }

    private void Refresh()
    {
        OnPropertyChanged(nameof(ModifierKey));
        if (Source == HelpSource.None)
        {
            Picture = "";
            return;
        }

        var steps = Steps[Source];
        var (title, text, picture) = steps[StepIndex];
        StepTitle = L[title];
        StepText = L.Format(text, ModifierKey + " + C");
        StepOfText = L.Format("Help_StepOf", StepIndex + 1, steps.Length);
        NextText = StepIndex == steps.Length - 1 ? L["Help_GoToDownload"] : L["Help_Next"];
        Picture = picture;
    }
}
