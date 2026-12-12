using Rebuild.Core.Abstractions;
using Rebuild.Inventory.Parsing;

namespace Rebuild.Inventory.Scanners;

public sealed class WingetData
{
    public bool Available { get; set; }
    public string? Version { get; set; }
    public WingetExport? Export { get; set; }
    public string? ExportJson { get; set; }
    public List<WingetRow> ListRows { get; set; } = new();
    public List<string> Problems { get; set; } = new();
}

/// <summary>Talks to the winget CLI in a subprocess. Only read-only verbs: --version, export, list, search.</summary>
public sealed class WingetScanner
{
    private readonly IProcessRunner _proc;
    private readonly IFileSystem _fs;
    private readonly string _exe;

    public WingetScanner(IProcessRunner proc, IFileSystem fs, string exe = "winget")
    {
        _proc = proc;
        _fs = fs;
        _exe = exe;
    }

    private static readonly string[] Quiet = ["--accept-source-agreements", "--disable-interactivity"];

    public async Task<WingetData> ScanAsync(string exportFile, CancellationToken ct)
    {
        var data = new WingetData();
        var ver = await _proc.RunAsync(_exe, ["--version"], TimeSpan.FromSeconds(30), ct);
        if (!ver.Started || ver.ExitCode != 0)
        {
            data.Problems.Add(ver.Started ? $"winget --version failed (exit {ver.ExitCode})." : $"winget not found: {ver.StartError}");
            return data;
        }
        data.Available = true;
        data.Version = ver.StdOut.Trim();

        var exp = await _proc.RunAsync(_exe, ["export", "-o", exportFile, "--include-versions", .. Quiet], TimeSpan.FromMinutes(5), ct);
        // winget exits non-zero when some installed packages aren't in any source, but still writes the file.
        if (_fs.FileExists(exportFile))
        {
            try
            {
                data.ExportJson = _fs.ReadAllText(exportFile);
                data.Export = WingetExportParser.Parse(data.ExportJson);
            }
            catch (Exception ex)
            {
                data.Problems.Add($"Couldn't read winget export: {ex.Message}");
            }
        }
        else
        {
            data.Problems.Add(exp.TimedOut ? "winget export timed out." : $"winget export wrote no file (exit {exp.ExitCode}). {Trim(exp.StdErr + exp.StdOut)}");
        }

        var list = await _proc.RunAsync(_exe, ["list", .. Quiet], TimeSpan.FromMinutes(3), ct);
        if (list.ExitCode == 0 || list.StdOut.Length > 0)
        {
            data.ListRows = WingetTableParser.Parse(list.StdOut);
            if (data.ListRows.Count == 0) data.Problems.Add("Couldn't read the winget list table; matching falls back to name heuristics and search.");
        }
        return data;
    }

    public async Task<List<WingetRow>> SearchAsync(string name, CancellationToken ct)
    {
        var r = await _proc.RunAsync(_exe, ["search", "--name", name, "--count", "8", .. Quiet], TimeSpan.FromSeconds(45), ct);
        if (!r.Started || r.TimedOut) return [];
        return WingetTableParser.Parse(r.StdOut);
    }

    private static string Trim(string s) => s.Length > 300 ? s[..300] + "…" : s.Trim();
}
