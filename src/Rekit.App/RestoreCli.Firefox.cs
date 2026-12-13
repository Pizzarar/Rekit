using System.IO;
using Rekit.Core.Manifest;
using Rekit.Engine.Browsers;
using Rekit.Engine.Capture;
using Rekit.Engine.Restore;
using Rekit.Engine.Restore.Steps;

namespace Rekit.App;

public static partial class RestoreCli
{
    /// <summary>--firefox-backup: (re)makes just the encrypted Firefox backup in an existing bundle.</summary>
    public static int FirefoxBackup(string[] args)
    {
        var bundle = Bundle(args);
        var ctx = AppServices.BundleContext(bundle, new Rekit.Engine.Bundle.BundleOptions(),
            AppServices.FileLog(Path.Combine(bundle, "logs", $"firefox-backup-{DateTime.Now:yyyyMMdd-HHmmss}.log"), Console.WriteLine));
        var profile = FirefoxProfiles.Default(ctx.Fs, ctx.Sys);
        if (profile is null) { Console.Error.WriteLine("No Firefox profile found on this PC."); return 2; }
        if (ctx.Platform.IsProcessRunning("firefox.exe")) { Console.Error.WriteLine("Close Firefox first (every window), then run this again."); return 2; }
        var pw = SecretPrompt.Ask(SecretPrompt.NewFirefoxPassword, "Back up Firefox", "Cancel");
        if (pw is null) { Console.WriteLine("Cancelled; nothing changed."); return 1; }
        var before = ctx.Info.Problems.Count;
        FirefoxPart.Backup(ctx, profile, pw, default);
        pw = null;
        RewriteDocs(ctx);
        foreach (var p in ctx.Info.Problems.Skip(before)) Console.WriteLine($"{p.Severity}: {p.Message}");
        if (ctx.Info.Firefox is not { } f || ctx.Info.Problems.Skip(before).Any(p => p.Severity == "error")) return 1;
        Console.WriteLine($"Firefox profile '{f.ProfileName}' backed up: {f.Files} files, encrypted, read back OK -> {f.File}");
        return 0;
    }

    /// <summary>--firefox-restore: runs only the Firefox restore step (asks for the password).</summary>
    public static async Task<int> FirefoxRestore(string[] args)
    {
        var bundle = Bundle(args);
        var ctx = AppServices.RestoreContext(bundle, false, AppServices.FileLog(Path.Combine(bundle, "logs", "restore.log"), Console.WriteLine));
        if (ctx.Manifest.Bundle?.Firefox is null) { Console.Error.WriteLine("This bundle has no Firefox backup."); return 2; }
        var r = await new FirefoxRestoreStep().RunAsync(ctx, default);
        Console.WriteLine($"{RestoreReport.Label(r.Status)}: {r.Message}");
        return r.Status is StepStatus.Done or StepStatus.Skipped ? 0 : 1;
    }

    /// <summary>After a part runs on its own: manifest, checklist and hashes.json have to match the bundle again.</summary>
    private static void RewriteDocs(Rekit.Engine.Bundle.BundleContext ctx)
    {
        File.WriteAllText(ctx.Bundle.Manifest, ManifestSerializer.Serialize(ctx.Manifest));
        ChecklistPart.Write(ctx.Fs, ctx.Manifest, ctx.Bundle);
        new IndexPart().RunAsync(ctx, default).GetAwaiter().GetResult();
    }
}
