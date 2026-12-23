using Rekit.Core.Paths;
using Rekit.Engine.Tools;

namespace Rekit.Engine.Restore.Steps;

/// <summary>
/// Spec §10 step 1: admin, network and winget. With no network it adds the exported drivers with pnputil
/// (the "Wi-Fi/Ethernet driver missing on a fresh install" rescue), then checks again.
/// </summary>
public sealed class PreflightStep : RestoreStep
{
    public const string StepId = "preflight";
    public PreflightStep() : base(StepId, "Check admin rights, network and winget", Phases.Preflight) { }

    public override string Describe(RestoreContext ctx)
    {
        var drivers = ctx.Fs.DirectoryExists(ctx.Bundle.Drivers) ? " If there's no network, add the exported drivers from the bundle with pnputil and check again." : "";
        return "Confirm Rekit runs as admin, the internet works and winget answers; re-register App Installer if winget is missing." + drivers;
    }

    public override async Task<StepOutcome> RunAsync(RestoreContext ctx, CancellationToken ct)
    {
        var notes = new List<string>();
        if (!ctx.Platform.IsElevated) notes.Add("not running as admin, so machine-wide installs will ask for permission one by one");

        var online = await ctx.Platform.HasInternetAsync(ct);
        if (!online && ctx.Fs.DirectoryExists(ctx.Bundle.Drivers))
        {
            ctx.Log("No internet. Adding the bundle's exported drivers with pnputil.");
            var r = await ctx.Proc.RunAsync("pnputil.exe", ["/add-driver", PathUtil.Combine(ctx.Bundle.Drivers, "*.inf"), "/subdirs", "/install"], TimeSpan.FromMinutes(20), ct);
            ctx.Log("pnputil exit " + r.ExitCode);
            for (var i = 0; i < 6 && !online; i++)
            {
                await Task.Delay(TimeSpan.FromSeconds(ctx.DryRun ? 0 : 5), ct);
                online = await ctx.Platform.HasInternetAsync(ct);
            }
            if (online) notes.Add("network came up after adding the exported drivers");
        }
        if (!online)
            return StepOutcome.Failed("No internet connection. Plug in Ethernet (or install the network driver from the bundle's drivers folder), then press Retry failed.");

        var winget = await WingetReady(ctx, ct);
        if (winget is not null) return StepOutcome.Failed(winget);

        // Refresh sources once so the first install doesn't stall on a stale index; failure here isn't fatal.
        await ctx.Proc.RunAsync("winget", ["source", "update", "--disable-interactivity"], TimeSpan.FromMinutes(5), ct);

        // A fresh Windows 11 comes with an old winget that the Store refuses (0x8A15005E, certificate mismatch), so every
        // Store app would fail. Update it first. winget ends itself while it's replaced, so its exit code says nothing.
        ctx.Log("Updating winget (App Installer).");
        await ctx.Proc.RunAsync("winget", Winget.SelfUpdateArgs, TimeSpan.FromMinutes(10), ct);
        string? after = null;
        for (var i = 0; i < 12; i++)
        {
            var v = await ctx.Proc.RunAsync("winget", ["--version"], TimeSpan.FromMinutes(1), ct);
            if (v.Started && v.ExitCode == 0) { after = v.StdOut.Trim(); break; }
            await ctx.Delay(TimeSpan.FromSeconds(5), ct);
        }
        if (after is null && await WingetReady(ctx, ct) is { } gone) return StepOutcome.Failed(gone);
        ctx.Log("winget " + after);
        return StepOutcome.Done(notes.Count == 0 ? "Admin, network and winget are ready." : "Ready, but " + string.Join("; ", notes) + ".");
    }

    /// <summary>Null when winget works, else the reason.</summary>
    internal static async Task<string?> WingetReady(RestoreContext ctx, CancellationToken ct)
    {
        var v = await ctx.Proc.RunAsync("winget", ["--version"], TimeSpan.FromMinutes(1), ct);
        if (v.Started && v.ExitCode == 0) return null;
        ctx.Log("winget didn't answer; re-registering App Installer.");
        await ctx.Proc.RunAsync("powershell.exe",
            ["-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", "Add-AppxPackage -RegisterByFamilyName -MainPackage Microsoft.DesktopAppInstaller_8wekyb3d8bbwe"],
            TimeSpan.FromMinutes(5), ct);
        v = await ctx.Proc.RunAsync("winget", ["--version"], TimeSpan.FromMinutes(1), ct);
        return v.Started && v.ExitCode == 0
            ? null
            : "winget isn't available yet. Open the Microsoft Store, update \"App Installer\", then press Retry failed.";
    }
}
