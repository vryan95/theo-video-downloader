using System.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace VideoDownloader.Localization;

public sealed record LanguageOption(string? Code, string NativeName)
{
    public override string ToString() => NativeName;
}

/// <summary>
/// Loads UI strings from embedded JSON files (Assets/Lang/&lt;code&gt;.json).
/// To add a language: copy en.json, translate it, and add an entry to <see cref="Available"/>.
/// XAML binds through the indexer, so switching language updates the UI live.
/// </summary>
public sealed class Localizer : INotifyPropertyChanged
{
    public static Localizer Instance { get; } = new();

    public static IReadOnlyList<LanguageOption> Available { get; } =
    [
        new("en", "English"),
        new("nl", "Nederlands"),
    ];

    private Dictionary<string, string> _strings = new();
    private readonly Dictionary<string, string> _fallback;

    private Localizer()
    {
        _fallback = Load("en");
        _strings = _fallback;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? LanguageChanged;

    public string CurrentCode { get; private set; } = "en";

    public CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en");

    public string this[string key] =>
        _strings.TryGetValue(key, out var value) ? value :
        _fallback.TryGetValue(key, out value) ? value : key;

    public string Format(string key, params object?[] args) => string.Format(Culture, this[key], args);

    /// <param name="code">Language code, or null to follow the operating system language.</param>
    public void SetLanguage(string? code)
    {
        code ??= CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        if (Available.All(l => l.Code != code)) code = "en";

        CurrentCode = code;
        Culture = CultureInfo.GetCultureInfo(code);
        _strings = code == "en" ? _fallback : Load(code);

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    private static Dictionary<string, string> Load(string code)
    {
        using var stream = typeof(Localizer).Assembly.GetManifestResourceStream($"Lang.{code}.json");
        if (stream is null) return new Dictionary<string, string>();
        return JsonSerializer.Deserialize(stream, LangJsonContext.Default.DictionaryStringString) ?? new();
    }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, string>))]
internal partial class LangJsonContext : System.Text.Json.Serialization.JsonSerializerContext;
