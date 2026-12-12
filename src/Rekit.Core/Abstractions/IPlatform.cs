namespace Rekit.Core.Abstractions;

/// <summary>
/// Windows operations the restore engine needs beyond files, registry and processes. Each has a fake in the
/// tests; the Windows implementations are only checked on real Windows.
/// </summary>
public interface IPlatform
{
    /// <summary>True when there's a working route to the internet (winget needs it).</summary>
    Task<bool> HasInternetAsync(CancellationToken ct);

    bool IsProcessRunning(string exeName);
    /// <summary>Asks the app to close, then ends it after <paramref name="grace"/>. Returns true when it's gone.</summary>
    Task<bool> CloseProcessAsync(string exeName, TimeSpan grace, CancellationToken ct);
    /// <summary>Starts a program without waiting (first-run launches).</summary>
    bool StartDetached(string fileName, string arguments);

    /// <summary>Points a known folder (Documents, Pictures, ...) at a new path. Doesn't move files.</summary>
    void SetKnownFolder(string name, string path);

    /// <summary>Windows says a reboot is pending (CBS, Windows Update, pending renames).</summary>
    bool IsRebootPending();

    /// <summary>Re-reads PATH from the registry so freshly installed CLIs (code, git) are found.</summary>
    void RefreshPath();

    /// <summary>Registers the one-shot "relaunch Rekit at sign-in" task (spec §10).</summary>
    Task<bool> RegisterResumeAsync(string exe, string arguments, CancellationToken ct);
    Task UnregisterResumeAsync(CancellationToken ct);

    /// <summary>Runs an installer with a normal (non-admin) token for per-user installers (spec §10).</summary>
    Task<ProcessResult> RunDeElevatedAsync(string fileName, string arguments, TimeSpan timeout, CancellationToken ct);

    /// <summary>Downloads over HTTPS to <paramref name="dest"/>.</summary>
    Task DownloadAsync(string url, string dest, CancellationToken ct);

    bool IsElevated { get; }
}
