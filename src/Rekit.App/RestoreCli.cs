using System.IO;
using Rekit.Engine.Bundle;
using Rekit.Engine.Restore;

namespace Rekit.App;

/// <summary>Command-line restore, bundle build and the bundle tools.</summary>
public static partial class RestoreCli
{
    public static readonly string[] BuildFlags =
        ["--no-installers", "--no-portable", "--no-configs-copy", "--no-userdata", "--no-driver-export", "--no-settings", "--no-nvidia", "--no-autounattend", "--bypass-nro", "--no-priority", "--firefox"];

    public static BundleOptions BuildOptions(string[] a) => new()
    {
        DownloadInstallers = !a.Contains("--no-installers"),
        CopyPortable = !a.Contains("--no-portable"),
        CaptureConfigs = !a.Contains("--no-configs-copy"),
        CopyUserFolders = !a.Contains("--no-userdata"),
        ExportDrivers = !a.Contains("--no-driver-export"),
        CaptureSettings = !a.Contains("--no-settings"),
        CaptureNvidia = !a.Contains("--no-nvidia"),
        WriteAutounattend = !a.Contains("--no-autounattend"),
        BypassNro = a.Contains("--bypass-nro"),
        WritePriority = !a.Contains("--no-priority"),
    };

    private static string Bundle(string[] args) =>
        Cli.BundleArg(args) ?? (AppServices.SelfExe is { } e && File.Exists(Path.Combine(Path.GetDirectoryName(e)!, "manifest.json"))
            ? Path.GetDirectoryName(e)!
            : throw new ArgumentException("Pass --bundle <dir>."));

    /// <summary>0 when everything was copied, 3 when the bundle is missing something (the checklist lists what).</summary>
    public static async Task<int> BuildBundleAsync(string outDir, BundleOptions opt)
    {
        var log = AppServices.FileLog(Path.Combine(outDir, "logs", $"build-{DateTime.Now:yyyyMMdd-HHmmss}.log"));
        var ctx = AppServices.BundleContext(outDir, opt, log);
        await BundleBuilder.BuildAsync(ctx, BundleBuilder.DefaultParts(), new Progress(s => Console.WriteLine("  " + s)));
        var info = ctx.Info;
        Console.WriteLine($"Bundle built: {info.Installers.Count} installers, {info.Portable.Count} portable apps, {info.Configs.Count(c => c.Skipped is null)} app configs, {info.UserData.Count} user folders, {info.DriverInfCount} driver files, NVIDIA settings {info.NvidiaSettingCount}.");
        foreach (var p in info.Problems) Console.WriteLine($"{p.Severity}: [{p.Area}] {p.Message}");
        if (File.Exists(ctx.Bundle.ChecklistHtml)) Console.WriteLine("Read before you wipe: " + ctx.Bundle.ChecklistHtml);
        if (info.NotCopied.Count > 0) Console.WriteLine($"Not in the bundle: {info.NotCopied.Count} item(s) on the Windows drive. The checklist lists them.");
        var errors = info.Problems.Count(p => p.Severity == "error");
        if (errors == 0) return 0;
        Console.WriteLine($"INCOMPLETE: {errors} error(s) above. Don't wipe this PC until they're fixed and the build ends without errors.");
        return 3;
    }

    public static async Task<int> RestoreAsync(string[] args)
    {
        var bundle = Bundle(args);
        var dry = args.Contains("--dry-run");
        var log = dry ? Console.WriteLine : AppServices.FileLog(Path.Combine(bundle, "logs", "restore.log"), Console.WriteLine);
        var ctx = AppServices.RestoreContext(bundle, dry, log);
        var engine = new RestoreEngine(ctx, PlanBuilder.Build(ctx));
        if (dry)
        {
            var plan = engine.DescribePlan();
            Directory.CreateDirectory(ctx.Bundle.RestoreDir);
            File.WriteAllText(ctx.Bundle.PlanMd, plan);
            Console.WriteLine(plan);
            Console.WriteLine("Dry run: nothing was changed. Plan saved to " + ctx.Bundle.PlanMd);
            return 0;
        }
        if (!AppServices.IsElevated) Console.WriteLine("Not running as admin: machine-wide installs will ask for permission one by one. Run from an admin terminal to avoid that.");
        var r = await engine.RunAsync(new RestoreRunOptions
        {
            RetryFailed = args.Contains("--retry-failed"),
            ResumeExe = AppServices.SelfExe,
            ResumeArgs = AppServices.ResumeArgs(bundle),
        });
        Console.WriteLine($"Done {r.Done}, already in place {r.Skipped}, failed {r.Failed}, need you {r.NeedsUser}, waiting {r.Deferred}.");
        if (r.RebootNeeded && args.Contains("--auto-restart") && r.ResumeRegistered && AppServices.ScheduleRestart(60))
            Console.WriteLine("Windows restarts in one minute to finish (shutdown /a stops it); Rekit carries on after you sign in.");
        else if (r.RebootNeeded) Console.WriteLine("Restart Windows to finish; Rekit carries on after you sign in.");
        Console.WriteLine("Report: " + ctx.Bundle.RestoreReportHtml);
        return r.Failed > 0 ? 3 : 0;
    }

    private sealed class Progress(Action<string> a) : IProgress<string>
    {
        public void Report(string value) => a(value);
    }
}
