using Rekit.Core.Abstractions;

namespace Rekit.Engine.Tools;

public sealed record RobocopyResult(int ExitCode, bool Success, string Summary, string? Error);

/// <summary>robocopy with the spec's switches. Exit codes 0-7 are success, 8 and up are failure.</summary>
public static class Robocopy
{
    public static bool IsSuccess(int exitCode) => exitCode is >= 0 and < 8;

    public static string Describe(int exitCode) => exitCode switch
    {
        0 => "nothing to copy (already up to date)",
        1 => "files copied",
        2 => "extra files at the destination, nothing copied",
        3 => "files copied; destination has extra files",
        < 8 => "files copied with some mismatches",
        8 => "some files could not be copied",
        16 => "robocopy failed (bad usage or no access)",
        _ => $"robocopy exit {exitCode}",
    };

    /// <param name="keepNewer">Restore uses /XO so a newer file on the new install isn't overwritten.</param>
    public static List<string> Args(string source, string dest, string? log, bool keepNewer, IEnumerable<string>? excludeDirs = null, IEnumerable<string>? excludeFiles = null)
    {
        var a = new List<string> { source, dest, "/E", "/COPY:DAT", "/DCOPY:DAT", "/R:1", "/W:1", "/MT:16", "/XJ", "/NP", "/NFL", "/NDL" };
        if (keepNewer) a.Add("/XO");
        var xd = excludeDirs?.ToList() ?? [];
        var xf = excludeFiles?.ToList() ?? [];
        if (xd.Count > 0) { a.Add("/XD"); a.AddRange(xd); }
        if (xf.Count > 0) { a.Add("/XF"); a.AddRange(xf); }
        if (log is not null) a.Add("/LOG+:" + log);
        return a;
    }

    public static async Task<RobocopyResult> RunAsync(IProcessRunner proc, string source, string dest, string? log, bool keepNewer,
        IEnumerable<string>? excludeDirs, IEnumerable<string>? excludeFiles, CancellationToken ct)
    {
        var r = await proc.RunAsync("robocopy.exe", Args(source, dest, log, keepNewer, excludeDirs, excludeFiles), TimeSpan.FromHours(6), ct);
        if (!r.Started) return new RobocopyResult(-1, false, "robocopy didn't start", r.StartError);
        if (r.TimedOut) return new RobocopyResult(-1, false, "robocopy timed out", null);
        var ok = IsSuccess(r.ExitCode);
        return new RobocopyResult(r.ExitCode, ok, Describe(r.ExitCode), ok ? null : Tail(r.StdOut + r.StdErr, 1200));
    }

    /// <summary>Splits recipe-style exclude globs into robocopy's directory and file lists.</summary>
    public static (List<string> Dirs, List<string> Files) SplitExcludes(IEnumerable<string> globs)
    {
        var dirs = new List<string>();
        var files = new List<string>();
        foreach (var g in globs)
        {
            // "*.log" style (has an extension pattern) excludes files; bare names and *cache* exclude both.
            if (g.Contains('.') && g.StartsWith('*')) files.Add(g);
            else { dirs.Add(g); files.Add(g); }
        }
        return (dirs, files);
    }

    public static string Tail(string s, int max) => s.Length <= max ? s.Trim() : "…" + s[^max..].Trim();
}
