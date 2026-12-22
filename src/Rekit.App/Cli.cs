using System.IO;
using System.Runtime.InteropServices;
using Rekit.Core.Models;
using Rekit.Core.Paths;
using Rekit.Core.Text;
using Rekit.Inventory;

namespace Rekit.App;

/// <summary>Rekit --scan --out &lt;dir&gt; [options]. Same scan as the window, no review step.</summary>
public static partial class Cli
{
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(int processId);

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr GetStdHandle(int nStdHandle);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetFileType(IntPtr hFile);

    /// <summary>
    /// Rekit.exe is a window app. Run through Rekit.com (or with output redirected) it already has real stdout/stderr
    /// pipes: write UTF-8 to them. Run straight from a terminal it has none: borrow the terminal's console so the text
    /// at least shows (the terminal won't wait for it; Rekit.com does).
    /// </summary>
    private static void SetUpConsole()
    {
        var hasPipes = OperatingSystem.IsWindows() && GetFileType(GetStdHandle(-11)) != 0;
        if (!hasPipes) AttachConsole(-1);
        var utf8 = new System.Text.UTF8Encoding(false);
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true });
        Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });
    }

    private const string Help = """
Rekit 1.1

Run these from a terminal as .\Rekit.com (cmd also takes plain "Rekit"): Rekit.com waits for the result, prints it and returns
its exit code. Rekit.exe on its own is the window app; a terminal doesn't wait for it.

Usage:
  Rekit                              open the capture window (or the restore window when run from a bundle)
  Rekit --scan  --out <dir> [scan options]    inventory only (writes manifest.json and the report)
  Rekit --build --out <dir> [scan options] [build options]
                                          inventory plus the full bundle (installers, configs, user folders,
                                          drivers, settings, NVIDIA profiles, checklist, autounattend.xml)
  Rekit --restore --bundle <dir> [--dry-run] [--retry-failed] [--auto-restart]
                                          restore on the new install, in this console; --auto-restart restarts
                                          Windows by itself (one minute's warning) when a step needs it
  Rekit --restore-ui --bundle <dir> [--start]  restore window
  Rekit --revert-settings --bundle <dir>       undo every Windows/NVIDIA setting Rekit changed
  Rekit --checklist --bundle <dir>             rewrite checklist.html
  Rekit --autounattend --bundle <dir> [--bypass-nro]  rewrite autounattend.xml
  Rekit --verify --bundle <dir>                check every file in the bundle against its recorded hash
  Rekit --nvidia-diff --bundle <dir>           compare the bundle's NVIDIA settings with the driver's now
  Rekit --firefox-backup --bundle <dir>        (re)make the encrypted Firefox profile backup (asks for a password)
  Rekit --firefox-restore --bundle <dir>       restore that backup into a new Firefox profile (asks for it again)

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
  --keep-unused          keep apps that weren't opened in the last 90 days (they're left out by default)
  --unused-days <n>      how many days counts as unused (default 90)
  --no-cleanup           skip the list of the biggest files and folders on the OS drive

Build options:
  --no-installers --no-portable --no-configs-copy --no-userdata --no-driver-export
  --no-settings --no-nvidia --no-autounattend --bypass-nro --no-priority
  --firefox              also back up the Firefox profile, encrypted with a password you type (never saved)

Install first: priority.json in the bundle lists apps installed straight after the pre-flight check, in order
(Steam and Bitwarden unless you edit it).

Exit codes: 0 fine, 1 failed, 2 bad arguments or nothing to do, 3 finished with failed steps (restore) or an
incomplete bundle (build).

Capture only reads the PC and writes into the bundle folder. Restore logs every registry change with its
earlier value (restore\changes.json) and backs up any file it replaces as <name>.rekit-bak.
""";

    private static readonly string[] Commands = ["--scan", "--build", "--restore", "--revert-settings", "--checklist", "--autounattend", "--verify", "--nvidia-diff", "--export-drivers", "--firefox-backup", "--firefox-restore", "--help", "-h", "/?"];

    /// <summary>Options the windows understand; anything else that looks like an option goes to the command line.</summary>
    private static readonly string[] WindowOptions = ["--restore-ui", "--bundle", "--start", "--resume"];

    /// <summary>
    /// True for a command-line run. An unknown option counts too, so a typo prints an error (exit 2) instead of opening
    /// a window that a script would wait on forever.
    /// </summary>
    public static bool IsCli(string[] args) =>
        args.Any(a => Commands.Contains(a)) ||
        args.Any(a => (a.StartsWith('-') || (a.StartsWith('/') && a.Length <= 3)) && !WindowOptions.Contains(a));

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
        SetUpConsole();
        if (Environment.GetEnvironmentVariable("REKIT_CONSOLE") != "1") Console.WriteLine();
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
            if (args.Contains("--firefox-backup")) return RestoreCli.FirefoxBackup(args);
            if (args.Contains("--firefox-restore")) return await RestoreCli.FirefoxRestore(args);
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
        bool keepUnused = false, cleanup = true;
        var unusedDays = 90;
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
                    case "--keep-unused": keepUnused = true; break;
                    case "--unused-days": unusedDays = int.TryParse(Next(), out var ud) && ud >= 0 ? ud : throw new ArgumentException("--unused-days needs a number of days"); break;
                    case "--no-cleanup": cleanup = false; break;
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
            opt.UntickUnused = !keepUnused;
            opt.UnusedDays = unusedDays;
            opt.FindBigItems = cleanup;

            Console.WriteLine($"Scanning {sys.GetMachine().Name}. This only reads; nothing on the PC changes.");
            var outcome = await service.ScanAsync(opt, new SyncProgress(s => Console.WriteLine("  " + s)));
            var files = CaptureWriter.Write(outDir, outcome);
            PrintSummary(outcome.Result, files);
            if (build)
            {
                if (args.Contains("--firefox"))
                {
                    if (!AppServices.HasFirefoxProfile()) Console.WriteLine("No Firefox profile found, so there's no Firefox backup to make.");
                    else if (new Rekit.Engine.Windows.WindowsPlatform(new Rekit.Inventory.Windows.ProcessRunner()).IsProcessRunning("firefox.exe"))
                        Console.WriteLine("Firefox is open, so its profile won't be backed up. Close it and run: Rekit.com --firefox-backup --bundle \"" + outDir + "\"");
                    else
                    {
                        bopt.FirefoxPassword = SecretPrompt.Ask(SecretPrompt.NewFirefoxPassword, "Back up Firefox", "Skip");
                        if (bopt.FirefoxPassword is null) Console.WriteLine("Firefox backup skipped (no password).");
                    }
                }
                Console.WriteLine();
                Console.WriteLine("Building the bundle. This copies files into it and changes nothing else on this PC.");
                var open = Rekit.Engine.Bundle.BundleBuilder.OpenApps(new Rekit.Engine.Windows.WindowsPlatform(new Rekit.Inventory.Windows.ProcessRunner()));
                if (open.Count > 0) Console.WriteLine($"Warning: {string.Join(", ", open)} open. Close them first for a complete copy (open apps lock some files).");
                return await RestoreCli.BuildBundleAsync(outDir, bopt);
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
        var unused = r.Apps.Where(a => a.Unused && !a.Include).ToList();
        Console.WriteLine($"Last opened known for {r.Apps.Count(a => a.LastUsedUtc is not null)} of {r.Apps.Count} apps; left out as unused: {(unused.Count == 0 ? "none" : string.Join(", ", unused.Select(a => $"{a.Name} ({Format.Date(a.LastUsedUtc)})")))}");
        var left = r.BigItems.Where(b => b.CopiedByRekit && !b.Include).ToList();
        if (r.BigItems.Count > 0)
            Console.WriteLine($"Big items on the OS drive: {r.BigItems.Count}; left out of the bundle: {(left.Count == 0 ? "none" : string.Join(", ", left.Select(b => $"{b.Path} ({Format.Bytes(b.SizeBytes)})")))}");
        foreach (var f in r.Findings.Where(f => f.Severity != Severity.Info))
            Console.WriteLine($"{f.Severity}: {f.Message}");
        Console.WriteLine();
        Console.WriteLine("Wrote " + files.Manifest);
        Console.WriteLine("Wrote " + files.ReportHtml);
        Console.WriteLine("Open the window (run Rekit with no options) to review matches and ticks before you rely on it.");
    }

    /// <summary>Progress that reports on the calling thread (no UI thread in CLI mode).</summary>
    private sealed class SyncProgress(Action<string> a) : IProgress<string>
    {
        public void Report(string value) => a(value);
    }
}
