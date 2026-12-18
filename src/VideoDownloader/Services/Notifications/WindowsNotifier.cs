#if WINDOWS
using System.Runtime.Versioning;
using Microsoft.Toolkit.Uwp.Notifications;
using VideoDownloader.Localization;

namespace VideoDownloader.Services.Notifications;

/// <summary>Windows 10/11 toast notifications (shown in the Action Center too).</summary>
[SupportedOSPlatform("windows10.0.17763.0")]
public sealed class WindowsNotifier : INotifier
{
    public WindowsNotifier()
    {
        // Fires for clicks on the toast or its button, also after a restart of the app.
        ToastNotificationManagerCompat.OnActivated += e =>
        {
            var args = ToastArguments.Parse(e.Argument);
            if (args.TryGetValue("file", out var file))
                Clicked?.Invoke(this, file);
        };
    }

    public event EventHandler<string>? Clicked;

    public void Show(string title, string body, string file)
    {
        try
        {
            new ToastContentBuilder()
                .AddArgument("file", file)
                .AddText(title)
                .AddText(body)
                .AddButton(new ToastButton()
                    .SetContent(Localizer.Instance["Notify_ShowInFolder"])
                    .AddArgument("file", file))
                .Show();
        }
        catch
        {
            // Notifications turned off by the user or by policy.
        }
    }

    /// <summary>Removes the app's notification registration (called on uninstall).</summary>
    public static void Uninstall()
    {
        try { ToastNotificationManagerCompat.Uninstall(); } catch { /* best effort */ }
    }
}
#endif
