using System.Collections.Concurrent;
using System.Net;
using Tmds.DBus.Protocol;
using VideoDownloader.Localization;

namespace VideoDownloader.Services.Notifications;

/// <summary>
/// Linux desktop notifications through the freedesktop.org D-Bus service
/// (GNOME, KDE, Cinnamon, XFCE, mako, dunst, swaync, …).
/// </summary>
public sealed class FreeDesktopNotifier : INotifier
{
    private const string Service = "org.freedesktop.Notifications";
    private const string ObjectPath = "/org/freedesktop/Notifications";

    private readonly ConcurrentDictionary<uint, string> _files = new();
    private Task<DBusConnection?>? _connecting;

    public event EventHandler<string>? Clicked;

    public void Show(string title, string body, string file) => _ = ShowAsync(title, body, file);

    /// <returns>The notification id, or null when no notification service is available.</returns>
    internal async Task<uint?> ShowAsync(string title, string body, string file)
    {
        try
        {
            if (await (_connecting ??= ConnectAsync()) is not { } connection) return null;

            var id = await connection.CallMethodAsync(CreateNotify(connection, title, body),
                (m, _) => m.GetBodyReader().ReadUInt32(), null);
            _files[id] = file;
            return id;
        }
        catch
        {
            // No notification daemon running: nothing to show, nothing to break.
            return null;
        }
    }

    private static MessageBuffer CreateNotify(DBusConnection connection, string title, string body)
    {
        using var writer = connection.GetMessageWriter();
        {
            writer.WriteMethodCallHeader(Service, ObjectPath, Service, "Notify", "susssasa{sv}i");
            writer.WriteString(Localizer.Instance["App_Name"]);   // app_name
            writer.WriteUInt32(0);                                // replaces_id
            writer.WriteString(IconPath() ?? "");                 // app_icon
            writer.WriteString(title);                            // summary
            writer.WriteString(WebUtility.HtmlEncode(body));      // body (may be parsed as markup)
            // "default" = clicking the notification itself; the second pair is a visible button where supported.
            writer.WriteArray(new[] { "default", Localizer.Instance["Notify_ShowInFolder"], "show", Localizer.Instance["Notify_ShowInFolder"] });
            var hints = writer.WriteDictionaryStart();
            writer.WriteDictionaryEnd(hints);
            writer.WriteInt32(-1);                                // expire_timeout: server default
            return writer.CreateMessage();
        }
    }

    private async Task<DBusConnection?> ConnectAsync()
    {
        var connection = DBusConnection.Session;
        if (connection is null) return null;
        await connection.ConnectAsync();

        await connection.AddMatchAsync(
            new MatchRule { Type = MessageType.Signal, Interface = Service, Member = "ActionInvoked", Path = ObjectPath },
            (m, _) => { var r = m.GetBodyReader(); return (Id: r.ReadUInt32(), Action: r.ReadString()); },
            n =>
            {
                if (n.HasValue && _files.TryRemove(n.Value.Id, out var file))
                    Clicked?.Invoke(this, file);
            },
            emitOnCapturedContext: false, ObserverFlags.None, null);

        await connection.AddMatchAsync(
            new MatchRule { Type = MessageType.Signal, Interface = Service, Member = "NotificationClosed", Path = ObjectPath },
            (m, _) => m.GetBodyReader().ReadUInt32(),
            n =>
            {
                // Some servers send "closed" just before "action invoked"; keep the entry briefly.
                if (n.HasValue)
                {
                    var id = n.Value;
                    _ = Task.Delay(TimeSpan.FromSeconds(5)).ContinueWith(_ => _files.TryRemove(id, out string? _));
                }
            },
            emitOnCapturedContext: false, ObserverFlags.None, null);

        return connection;
    }

    private static string? IconPath()
    {
        try
        {
            var path = Path.Combine(AppPaths.DataDir, "icon.png");
            if (!File.Exists(path))
            {
                using var src = Avalonia.Platform.AssetLoader.Open(new Uri($"avares://{typeof(FreeDesktopNotifier).Assembly.GetName().Name}/Assets/icon.png"));
                using var dst = File.Create(path);
                src.CopyTo(dst);
            }
            return path;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Opens the file manager with the file selected (org.freedesktop.FileManager1:
    /// Nautilus, Dolphin, Nemo, Caja, Thunar, …). Returns false when no file manager offers it.
    /// </summary>
    public static async Task<bool> TryRevealAsync(string file)
    {
        try
        {
            var connection = DBusConnection.Session;
            if (connection is null) return false;
            await connection.ConnectAsync();
            await connection.CallMethodAsync(CreateShowItems(connection, file)).WaitAsync(TimeSpan.FromSeconds(5));
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static MessageBuffer CreateShowItems(DBusConnection connection, string file)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader("org.freedesktop.FileManager1", "/org/freedesktop/FileManager1",
            "org.freedesktop.FileManager1", "ShowItems", "ass");
        writer.WriteArray(new[] { new Uri(file).AbsoluteUri });
        writer.WriteString(""); // startup id
        return writer.CreateMessage();
    }
}
