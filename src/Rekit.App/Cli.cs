using System.IO;
using System.Runtime.InteropServices;
using Rekit.Core.Models;
using Rekit.Core.Paths;
using Rekit.Core.Text;
using Rekit.Inventory;

namespace Rekit.App;

/// <summary>Rekit.exe --scan --out &lt;dir&gt; [options]. Same scan as the window, no review step.</summary>
public static partial class Cli
{
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(int processId);

    private const string Help = """
Rekit 0.5

Usage:
  Rekit.exe                              open the capture window (or the restore window when run from a bundle)
  Rekit.exe --scan  --out <dir> [scan options]    inventory only (writes manifest.json and the report)
  Rekit.exe --build --out <dir> [scan options] [build options]
                                          inventory plus the full bundle (installers, configs, user folders,
                                          drivers, settings, NVIDIA profiles, checklist, autounattend.xml)
  Rekit.exe --restore --bundle <dir> [--dry-run] [--retry-failed]
                                          restore on the new install, in this console
  Rekit.exe --restore-ui --bundle <dir> [--start]  restore window
  Rekit.exe --revert-settings --bundle <dir>       undo every Windows/NVIDIA setting Rekit changed
  Rekit.exe --checklist --bundle <dir>             rewrite checklist.html
  Rekit.exe --autounattend --bundle <dir> [--bypass-nro]  rewrite autounattend.xml
  Rekit.exe --verify --bundle <dir>                check every file in the bundle against its recorded hash
  Rekit.exe --nvidia-diff --bundle <dir>           compare the bundle's NVIDIA settings with the driver's now

Scan options:
  --out <dir>            bundle folder to write (default: <first non-OS drive>\RekitBundle)
  --portable <dir>       a folder of portable apps; repeat for more
  --recipes <dir>        extra recipe folder; repeat for more (<out>\recipes is always read)
  --include-downloads    mark Downloads for copying
  --no-search            skip winget search for unmatched apps (faster)
  --no-store             skip Store apps
  --no-drivers           skip the driver list
  --no-configs           skip the config folder suggestions
  --quick                don't measure user folder sizes

Build options:
  --no-installers --no-portable --no-configs-copy --no-userdata --no-driver-export
  --no-settings --no-nvidia --no-autounattend --bypass-nro

Capture only reads the PC and writes into the bundle folder. Restore logs every registry change with its
earlier value (restore\changes.json) and backs up any file it replaces as <name>.rekit-bak.
""";

    private static readonly string[] Commands = ["--scan", "--build", "--restore", "--revert-settings", "--checklist", "--autounattend", "--verify", "--nvidia-diff", "--export-drivers", "--help", "-h", "/?"];

    public static bool IsCli(string[] args) => args.Any(a => Commands.Contains(a));

    /// <summary>The bundle to open in the restore window, or null for the capture window.</summary>
    public static string? RestoreBundle(string[] args)
    {
        if (args.Contains("--restore-ui")) return BundleArg(args) ?? ExeDir();
        if (args.Length == 0 && ExeDir() is { } d && File.Exists(Path.Combine(d, "manifest.json"))) return d;
        return null;
    }

    private static string? ExeDir() => AppServices.SelfExe is { } e ? Path.GetDirectoryName(e) : null;

    public static string? BundleArg(string[] args)
    {
        var i = Array.IndexOf(args, "--bundle");
        return i >= 0 && i + 1 < args.Length ? Path.GetFullPath(args[i + 1]) : null;
    }

    public static async Task<int> RunAsync(string[] args)
    {
        AttachConsole(-1);
        Console.WriteLine();
        if (args.Any(a => a is "--help" or "-h" or "/?"))
        {
            Console.WriteLine(Help);
            return 0;
        }
        try
        {
            if (args.Contains("--restore")) return await RestoreCli.RestoreAsync(args);
            if (args.Contains("--revert-settings")) return await RestoreCli.RevertAsync(args);
            if (args.Contains("--checklist")) return RestoreCli.Checklist(args);
            if (args.Contains("--autounattend")) return RestoreCli.Autounattend(args);
            if (args.Contains("--verify")) return RestoreCli.Verify(args);
            if (args.Contains("--nvidia-diff")) return RestoreCli.NvidiaDiff(args);
            if (args.Contains("--export-drivers")) return await RestoreCli.ExportDriversAsync(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
        var build = args.Contains("--build");
        var bopt = RestoreCli.BuildOptions(args);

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
                    case "--scan": case "--build": break;
                    case var o when RestoreCli.BuildFlags.Contains(o): break;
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
            if (build)
            {
                Console.WriteLine();
                Console.WriteLine("Building the bundle. This copies files into it and changes nothing else on this PC.");
                await RestoreCli.BuildBundleAsync(outDir, bopt);
            }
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
        Console.WriteLine("Open the window (run Rekit.exe with no options) to review matches and ticks before you rely on it.");
    }

    /// <summary>Progress that reports on the calling thread (no UI thread in CLI mode).</summary>
    private sealed class SyncProgress(Action<string> a) : IProgress<string>
    {
        public void Report(string value) => a(value);
    }
}
