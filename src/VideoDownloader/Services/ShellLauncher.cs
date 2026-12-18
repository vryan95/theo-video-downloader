using System.Diagnostics;

namespace VideoDownloader.Services;

/// <summary>Opens files and folders with the operating system's default programs.</summary>
public static class ShellLauncher
{
    public static void Open(string path)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            else if (OperatingSystem.IsMacOS())
                Process.Start("open", [path]);
            else
                Process.Start("xdg-open", [path]);
        }
        catch
        {
            // Nothing sensible to show; the file is still in the download folder.
        }
    }

    /// <summary>Opens the folder containing <paramref name="file"/> and highlights it where supported.</summary>
    public static void RevealInFolder(string file)
    {
        try
        {
            if (OperatingSystem.IsWindows() && File.Exists(file))
                Process.Start("explorer.exe", ["/select,", file]);
            else if (OperatingSystem.IsMacOS() && File.Exists(file))
                Process.Start("open", ["-R", file]);
            else if (OperatingSystem.IsLinux() && File.Exists(file))
                _ = RevealOnLinuxAsync(file);
            else
                Open(Directory.Exists(file) ? file : Path.GetDirectoryName(file) ?? file);
        }
        catch
        {
            // ignore
        }
    }

    private static async Task RevealOnLinuxAsync(string file)
    {
        // Ask the file manager to select the file; plain "open folder" if it can't.
        if (!await Notifications.FreeDesktopNotifier.TryRevealAsync(file))
            Open(Path.GetDirectoryName(file) ?? file);
    }
}
