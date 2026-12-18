using Velopack;
using Velopack.Sources;

namespace VideoDownloader.Services;

/// <summary>
/// Self-update from the latest GitHub release, using Velopack packages built by CI.
/// Updates are downloaded quietly at startup and installed when the app closes
/// (or right away if the user chooses "Restart now"), so nobody is interrupted mid-task.
/// </summary>
public sealed class AppUpdater
{
    private UpdateManager? _manager;
    private UpdateInfo? _pending;

    public bool UpdateReady => _pending is not null;

    public string? PendingVersion => _pending?.TargetFullRelease.Version.ToString();

    /// <returns>true when a newer version has been downloaded and is ready to install.</returns>
    public async Task<bool> CheckAndDownloadAsync(IProgress<double>? progress, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(AppInfo.UpdateRepository))
            return false;

        _manager ??= new UpdateManager(new GithubSource(AppInfo.UpdateRepository, accessToken: null, prerelease: false));

        // Running from a development build or an unpacked copy: nothing to update.
        if (!_manager.IsInstalled)
            return false;

        var info = await _manager.CheckForUpdatesAsync().WaitAsync(TimeSpan.FromSeconds(30), ct);
        if (info is null)
            return false;

        await _manager.DownloadUpdatesAsync(info, p => progress?.Report(p / 100.0), ct);
        _pending = info;
        return true;
    }

    public void RestartNow()
    {
        if (_manager is not null && _pending is not null)
            _manager.ApplyUpdatesAndRestart(_pending.TargetFullRelease);
    }

    /// <summary>Call when the app is closing: hands the downloaded update to Velopack's installer.</summary>
    public void ApplyOnExit()
    {
        if (_manager is null || _pending is null) return;
        try
        {
            _manager.WaitExitThenApplyUpdates(_pending.TargetFullRelease, silent: true, restart: false);
        }
        catch
        {
            // Velopack also applies pending updates automatically on the next start.
        }
    }
}
