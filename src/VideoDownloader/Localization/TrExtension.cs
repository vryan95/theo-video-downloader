using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace VideoDownloader.Localization;

/// <summary>XAML usage: <c>Text="{l:Tr Main_Download}"</c>. Updates live when the language changes.</summary>
public sealed class TrExtension : MarkupExtension
{
    public TrExtension(string key) => Key = key;

    public string Key { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new ReflectionBinding($"[{Key}]")
        {
            Source = Localizer.Instance,
            Mode = BindingMode.OneWay,
        };
}
