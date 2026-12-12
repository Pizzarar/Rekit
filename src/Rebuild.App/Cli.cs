using System.IO;
using System.Runtime.InteropServices;
using Rebuild.Core.Models;
using Rebuild.Core.Paths;
using Rebuild.Core.Text;
using Rebuild.Inventory;

namespace Rebuild.App;

/// <summary>Rebuild.exe --scan --out &lt;dir&gt; [options]. Same scan as the window, no review step.</summary>
public static partial class Cli
{
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(int processId);

    private const string Help = """
Rebuild 0.1 (M1: read-only inventory)

Usage:
  Rebuild.exe                         open the window
  Rebuild.exe --scan --out <dir> [options]

Options:
  --out <dir>            bundle folder to write (default: <first non-OS drive>\RebuildBundle)
  --portable <dir>       a folder of portable apps; repeat for more
  --recipes <dir>        extra recipe folder; repeat for more (<out>\recipes is always read)
  --include-downloads    mark Downloads for copying
  --no-search            skip winget search for unmatched apps (faster)
  --no-store             skip Store apps
  --no-drivers           skip the driver list
  --no-configs           skip the config folder suggestions
  --quick                don't measure user folder sizes

Writes manifest.json, report.md, report.html, winget\apps.json, matches.json,
recipes\suggested\*.yaml and logs\ into the bundle folder. Nothing else on the PC is changed.
""";

    public static bool IsCli(string[] args) =>
        args.Any(a => a is "--scan" or "--help" or "-h" or "/?");

    public static async Task<int> RunAsync(string[] args)
    {
        AttachConsole(-1);
        Console.WriteLine();
        if (args.Any(a => a is "--help" or "-h" or "/?"))
        {
            Console.WriteLine(Help);
            return 0;
        }

        string? outDir = null;
        var portable = new List<string>();
        var recipes = new List<string>();
        bool downloads = false, search = true, store = true, drivers = true, configs = true, measure = true;
        for (var i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
            try
            {
                switch (args[i])
                {
                    case "--scan": break;
                    case "--out": outDir = Next(); break;
                    case "--portable": portable.Add(Next()); break;
                    case "--recipes": recipes.Add(Next()); break;
                    case "--include-downloads": downloads = true; break;
                    case "--no-search": search = false; break;
                    case "--no-store": store = false; break;
                    case "--no-drivers": drivers = false; break;
                    case "--no-configs": configs = false; break;
                    case "--quick": measure = false; break;
                    default:
                        Console.Error.WriteLine($"Unknown option {args[i]}. Try --help.");
                        return 2;
                }
            }
            catch (ArgumentException ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 2;
            }
        }

        var service = ScanSetup.CreateService(out var sys);
        outDir ??= ScanSetup.DefaultOutDir(sys);
        if (outDir is null)
        {
            Console.Error.WriteLine("No drive other than the OS drive was found. Pass --out <dir>.");
            return 2;
        }
        outDir = Path.GetFullPath(outDir);
        if (PathUtil.IsOnDrive(outDir, sys.OsDrive))
            Console.WriteLine($"Warning: {outDir} is on the OS drive ({sys.OsDrive}). A reinstall wipes it; copy the bundle somewhere safe.");

        var work = ScanSetup.NewWorkDir();
        try
        {
            var opt = ScanSetup.Options(outDir, work);
            opt.PortableFolders = portable;
            opt.RecipeFolders.AddRange(recipes);
            opt.IncludeDownloads = downloads;
            opt.UseWingetSearch = search;
            opt.ScanStore = store;
            opt.ScanDrivers = drivers;
            opt.SuggestConfigs = configs;
            opt.MeasureUserFolders = measure;

            Console.WriteLine($"Scanning {sys.GetMachine().Name}. This only reads; nothing on the PC changes.");
            var outcome = await service.ScanAsync(opt, new SyncProgress(s => Console.WriteLine("  " + s)));
            var files = CaptureWriter.Write(outDir, outcome);
            PrintSummary(outcome.Result, files);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Scan failed: " + ex);
            return 1;
        }
        finally
        {
            ScanSetup.TryDelete(work);
        }
    }

    private static void PrintSummary(ScanResult r, WrittenFiles files)
    {
        var inc = r.Apps.Where(a => a.Include).ToList();
        Console.WriteLine();
        Console.WriteLine($"Apps to reinstall: {inc.Count}  (A winget {inc.Count(a => a.Tier == Tier.A)}, B Store {inc.Count(a => a.Tier == Tier.B)}, C recipe {inc.Count(a => a.Tier == Tier.C)}, D manual {inc.Count(a => a.Tier == Tier.D)}, E portable {inc.Count(a => a.Tier == Tier.E)})");
        Console.WriteLine($"Excluded: {r.Apps.Count - inc.Count}   To confirm: {inc.Count(a => a.Match == MatchConfidence.Likely)}");
        Console.WriteLine($"Game libraries: {r.Libraries.Count}   Config folders ticked: {r.ConfigSuggestions.Count(c => c.Include)} of {r.ConfigSuggestions.Count}");
        Console.WriteLine($"User folders to copy: {string.Join(", ", r.UserFolders.Where(u => u.Include).Select(u => $"{u.Name} {Format.Bytes(u.SizeBytes)}"))}");
        foreach (var f in r.Findings.Where(f => f.Severity != Severity.Info))
            Console.WriteLine($"{f.Severity}: {f.Message}");
        Console.WriteLine();
        Console.WriteLine("Wrote " + files.Manifest);
        Console.WriteLine("Wrote " + files.ReportHtml);
        Console.WriteLine("Open the window (run Rebuild.exe with no options) to review matches and ticks before you rely on it.");
    }

    /// <summary>Progress that reports on the calling thread (no UI thread in CLI mode).</summary>
    private sealed class SyncProgress(Action<string> a) : IProgress<string>
    {
        public void Report(string value) => a(value);
    }
}
