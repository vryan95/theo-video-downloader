using VideoDownloader.Models;
using VideoDownloader.Services;
using VideoDownloader.ViewModels;

namespace VideoDownloader.Tests;

public class UrlTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=abc", true)]
    [InlineData("youtube.com/watch?v=abc", true)]
    [InlineData("  https://vimeo.com/123  ", true)]
    [InlineData("hello world", false)]
    [InlineData("just-text", false)]
    [InlineData("ftp://example.com/file", false)]
    [InlineData("", false)]
    public void NormalizeUrl_accepts_only_web_links(string input, bool valid) =>
        Assert.Equal(valid, MainWindowViewModel.NormalizeUrl(input) is not null);
}

public class ArgumentTests
{
    [Fact]
    public void SplitArguments_honours_quotes() =>
        Assert.Equal(["--cookies-from-browser", "firefox", "-o", "a b.%(ext)s"],
            DownloadService.SplitArguments("--cookies-from-browser firefox -o \"a b.%(ext)s\""));

    [Fact]
    public void Audio_download_converts_to_mp3_by_default()
    {
        var tools = new ToolManager();
        typeof(ToolManager).GetProperty(nameof(ToolManager.FfmpegPath))!.SetValue(tools, "/usr/bin/ffmpeg");
        var args = new DownloadService(tools).BuildArguments("https://x.com/v", DownloadKind.Audio, new AppSettings(), "/tmp", "nl").ToList();

        Assert.Contains("-x", args);
        Assert.Equal("mp3", args[args.IndexOf("--audio-format") + 1]);
        Assert.Contains("--no-playlist", args);
        Assert.Equal("https://x.com/v", args[^1]);
    }

    [Fact]
    public void Video_without_ffmpeg_uses_single_file_format()
    {
        var args = new DownloadService(new ToolManager())
            .BuildArguments("https://x.com/v", DownloadKind.Video, new AppSettings(), "/tmp", "en").ToList();

        Assert.Equal("b", args[args.IndexOf("-f") + 1]);
        Assert.DoesNotContain("--merge-output-format", args);
    }

    [Theory]
    [InlineData("ERROR: [generic] Unsupported URL: https://example.com", "Error_NotFound")]
    [InlineData("ERROR: [youtube] abc: Private video. Sign in if you've been granted access", "Error_Private")]
    [InlineData("ERROR: [youtube] abc: Video unavailable", "Error_Unavailable")]
    [InlineData("ERROR: Unable to download webpage: <urlopen error [Errno -2] Name or service not known>", "Error_Network")]
    [InlineData("ERROR: unable to write data: [Errno 28] No space left on device", "Error_DiskFull")]
    [InlineData("ERROR: [youtube] abc: Sign in to confirm you're not a bot", "Error_Blocked")]
    [InlineData("ERROR: something strange", "Error_Generic")]
    public void Errors_map_to_friendly_messages(string text, string key) =>
        Assert.Equal(key, DownloadService.ClassifyError(text));
}

public class LocalizationTests
{
    [Fact]
    public void All_languages_have_the_same_keys()
    {
        var asm = typeof(Localization.Localizer).Assembly;
        Dictionary<string, string> Load(string code)
        {
            using var s = asm.GetManifestResourceStream($"Lang.{code}.json")!;
            return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(s)!;
        }

        var en = Load("en");
        foreach (var lang in Localization.Localizer.Available.Where(l => l.Code != "en"))
        {
            var other = Load(lang.Code!);
            Assert.Empty(en.Keys.Except(other.Keys));
            Assert.Empty(other.Keys.Except(en.Keys));
        }
    }
}

public class HistoryTests
{
    [Fact]
    public void Keeps_only_the_last_50_and_survives_restart()
    {
        var file = Path.Combine(Path.GetTempPath(), $"vd-history-{Guid.NewGuid():N}.json");
        var history = new HistoryService(file);
        for (var i = 0; i < 60; i++)
            history.Add(new HistoryEntry { Url = $"https://x/{i}", Succeeded = true, FinishedAt = DateTimeOffset.Now });

        Assert.Equal(HistoryService.MaxEntries, history.Entries.Count);
        Assert.Equal("https://x/59", history.Entries[0].Url); // newest first

        var reloaded = new HistoryService(file);
        reloaded.Load();
        Assert.Equal(50, reloaded.Entries.Count);
        Assert.Equal("https://x/59", reloaded.Entries[0].Url);
        File.Delete(file);
    }
}

public class FolderTests
{
    [Fact]
    public void Video_and_audio_have_their_own_folder()
    {
        var s = new AppSettings { VideoFolder = "/v", AudioFolder = "/a" };
        Assert.Equal("/v", s.FolderFor(DownloadKind.Video));
        Assert.Equal("/a", s.FolderFor(DownloadKind.Audio));
    }

    [Fact]
    public void Defaults_are_existing_folders()
    {
        Assert.True(Directory.Exists(AppPaths.DefaultVideoFolder));
        Assert.True(Directory.Exists(AppPaths.DefaultAudioFolder));
    }
}

public class HelpTests
{
    [Fact]
    public void Steps_go_forward_and_back_to_the_first_question()
    {
        var help = new HelpViewModel();
        Assert.True(help.IsChooser);

        help.ChooseCommand.Execute(HelpSource.Website);
        Assert.Equal("Web1", help.Picture);
        help.NextCommand.Execute(null);
        Assert.Equal("Web2", help.Picture);
        Assert.Contains("+ C", help.StepText); // keyboard shortcut is filled in
        help.NextCommand.Execute(null);
        Assert.Equal("Paste", help.Picture);

        string? requested = "not raised";
        help.GoToDownloadRequested += (_, link) => requested = link;
        help.NextCommand.Execute(null); // last step: "Go to Download"
        Assert.Null(requested);

        help.BackCommand.Execute(null);
        help.BackCommand.Execute(null);
        help.BackCommand.Execute(null);
        Assert.True(help.IsChooser);
    }

    [Fact]
    public void Clipboard_check_recognises_a_link()
    {
        var help = new HelpViewModel();
        help.CheckClipboard("hello there");
        Assert.False(help.CheckNotALink); // not shown on the first question, only during the steps

        help.ChooseCommand.Execute(HelpSource.Website);
        Assert.True(help.CheckNotALink);

        help.CheckClipboard("https://www.youtube.com/watch?v=abc");
        Assert.True(help.CheckWorked);

        string? used = null;
        help.GoToDownloadRequested += (_, link) => used = link;
        help.UseLinkCommand.Execute(null);
        Assert.Equal("https://www.youtube.com/watch?v=abc", used);
    }
}

public class SettingsTests
{
    [Fact]
    public void Settings_are_saved_and_loaded_from_the_given_file()
    {
        var file = Path.Combine(Path.GetTempPath(), $"vd-settings-{Guid.NewGuid():N}.json");
        try
        {
            var settings = new SettingsService(file);
            settings.Current.Theme = AppTheme.Dark;
            settings.Current.Language = "nl";
            settings.Save();

            var reloaded = new SettingsService(file);
            reloaded.Load();
            Assert.Equal(AppTheme.Dark, reloaded.Current.Theme);
            Assert.Equal("nl", reloaded.Current.Language);
        }
        finally { File.Delete(file); }
    }
}
