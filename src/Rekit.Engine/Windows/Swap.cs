namespace Rekit.Engine.Windows;

/// <summary>
/// Another program (antivirus, search indexing, backup) can hold a file for a moment, and Windows then refuses to replace it.
/// Waits and tries again instead of giving up on the first refusal.
/// </summary>
public static class Swap
{
    /// <summary>About five seconds in all.</summary>
    private static readonly int[] WaitsMs = [20, 50, 100, 250, 500, 1000, 1500, 1500];

    public static void Move(string tmp, string dest) => Try(() => File.Move(tmp, dest, overwrite: true));

    public static void Try(Action act, Action<int>? wait = null)
    {
        wait ??= Thread.Sleep;
        for (var i = 0; ; i++)
        {
            try { act(); return; }
            catch (Exception ex) when (i < WaitsMs.Length && InUse(ex)) { wait(WaitsMs[i]); }
        }
    }

    /// <summary>Access denied, sharing violation or lock violation. A missing folder or a full disk won't fix itself.</summary>
    public static bool InUse(Exception ex) =>
        ex is UnauthorizedAccessException || (ex is IOException && (ex.HResult & 0xFFFF) is 32 or 33);
}
