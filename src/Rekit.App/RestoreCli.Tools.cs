using System.IO;
using System.Text.Json;
using Rekit.Core.Nvidia;
using Rekit.Engine.Capture;
using Rekit.Engine.Nvidia;
using Rekit.Engine.Restore;
using Rekit.Engine.Restore.Steps;
using Rekit.Engine.Windows;
using Rekit.Inventory.Windows;

namespace Rekit.App;

public static partial class RestoreCli
{
    public static async Task<int> RevertAsync(string[] args)
    {
        var bundle = Bundle(args);
        var ctx = AppServices.RestoreContext(bundle, false, AppServices.FileLog(Path.Combine(bundle, "logs", "revert.log"), Console.WriteLine));
        if (!File.Exists(ctx.Bundle.ChangeLog))
        {
            Console.WriteLine("Nothing to revert: Rekit hasn't changed any settings from this bundle.");
            return 0;
        }
        var r = await Reverter.RevertAsync(ctx);
        Console.WriteLine($"Reverted {r.Reverted} change(s).");
        foreach (var p in r.Problems) Console.WriteLine("  couldn't revert: " + p);
        Console.WriteLine("Sign out and back in to see taskbar and Explorer settings return.");
        return r.Problems.Count == 0 ? 0 : 1;
    }

    public static int NvidiaDiff(string[] args)
    {
        var bundle = Bundle(args);
        var ctx = AppServices.RestoreContext(bundle, true, _ => { });
        var cap = NvidiaStep.Load(ctx);
        if (cap is null) { Console.WriteLine("The bundle has no NVIDIA settings."); return 2; }
        if (!ctx.Nvidia.IsAvailable) { Console.WriteLine("The NVIDIA driver isn't installed (or this isn't an NVIDIA PC)."); return 2; }
        var lines = Rekit.Engine.Nvidia.NvidiaDiff.Compare(cap, ctx.Nvidia.ExportCustomized());
        if (lines.Count == 0) { Console.WriteLine("Every captured NVIDIA setting matches the driver now."); return 0; }
        Console.WriteLine($"{lines.Count} difference(s):");
        foreach (var l in lines) Console.WriteLine("  " + l);
        return 1;
    }

    /// <summary>Internal: run by the bundle build through runas. Exports third-party drivers to the folder given.</summary>
    public static async Task<int> ExportDriversAsync(string[] args)
    {
        var i = Array.IndexOf(args, "--export-drivers");
        if (i < 0 || i + 1 >= args.Length) { Console.Error.WriteLine("Usage: --export-drivers <dir>"); return 2; }
        var dir = args[i + 1];
        Directory.CreateDirectory(dir);
        var r = await new ProcessRunner().RunAsync("pnputil.exe", ["/export-driver", "*", dir], TimeSpan.FromMinutes(30));
        return r.Started ? r.ExitCode : -1;
    }

    public static int Checklist(string[] args)
    {
        var ctx = AppServices.RestoreContext(Bundle(args), true, _ => { });
        ChecklistPart.Write(ctx.Fs, ctx.Manifest, ctx.Bundle);
        Console.WriteLine("Wrote " + ctx.Bundle.ChecklistHtml);
        return 0;
    }

    public static int Autounattend(string[] args)
    {
        var bundle = Bundle(args);
        var opt = BuildOptions(args);
        var ctx = AppServices.BundleContext(bundle, opt, _ => { });
        new AutounattendPart().RunAsync(ctx, default).GetAwaiter().GetResult();
        File.WriteAllText(ctx.Bundle.Manifest, Rekit.Core.Manifest.ManifestSerializer.Serialize(ctx.Manifest));
        Console.WriteLine("Wrote " + ctx.Bundle.Autounattend + ". Copy it to the root of your Windows install USB stick.");
        return 0;
    }

    public static int Verify(string[] args)
    {
        var ctx = AppServices.RestoreContext(Bundle(args), true, _ => { });
        Console.WriteLine("Reading every file in the bundle back; this can take a while...");
        var r = Rekit.Engine.Docs.BundleVerifier.Verify(ctx.Fs, ctx.Bundle, ctx.Manifest);
        if (r.Ok) { Console.WriteLine($"Bundle OK: {r.Checked} file(s) checked."); return 0; }
        Console.WriteLine($"{r.Problems.Count} problem(s):");
        foreach (var p in r.Problems) Console.WriteLine("  " + p);
        return 1;
    }
}
