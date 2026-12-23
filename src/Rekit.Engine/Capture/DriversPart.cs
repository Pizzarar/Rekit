using Rekit.Engine.Bundle;
using Rekit.Engine.Tools;

namespace Rekit.Engine.Capture;

/// <summary>
/// Exports third-party drivers (pnputil /export-driver *) so pre-flight can install the network driver on a
/// fresh Windows with no internet. Needs admin; the app relaunches itself elevated for just this.
/// </summary>
public sealed class DriversPart : IBundlePart
{
    public string Name => "Export drivers";
    public bool Enabled(BundleContext ctx) => ctx.Options.ExportDrivers;

    public async Task RunAsync(BundleContext ctx, CancellationToken ct)
    {
        var dir = ctx.Bundle.Drivers;
        ctx.Fs.CreateDirectory(dir);
        int code;
        if (ctx.Platform.IsElevated)
        {
            var r = await ctx.Proc.RunAsync("pnputil.exe", ["/export-driver", "*", dir], TimeSpan.FromMinutes(30), ct);
            code = r.Started ? r.ExitCode : -1;
        }
        else if (ctx.Options.ExportDriversElevated is { } elevated)
        {
            code = await elevated(dir, ct);
        }
        else
        {
            ctx.Problem("Drivers", "Drivers weren't exported because Rekit wasn't running as administrator. Run the bundle build again as admin if your network adapter needs a driver Windows doesn't include.");
            return;
        }

        var infs = TreeCopy.Files(ctx.Fs, dir, []).Count(f => f.Full.EndsWith(".inf", StringComparison.OrdinalIgnoreCase));
        // Nothing to export only when the scan found none either; drivers that were seen but not exported are a problem.
        var none = code == 0 && infs == 0 && ctx.Manifest.Drivers.Count == 0;
        ctx.Info.DriversExported = code == 0 && infs > 0;
        ctx.Info.DriverInfCount = infs;
        ctx.Manifest.Drivers.Exported = ctx.Info.DriversExported;
        ctx.Manifest.Drivers.Count = infs;
        if (none) ctx.Log("No third-party drivers on this PC; Windows includes the ones it uses.");
        else if (!ctx.Info.DriversExported)
            ctx.Problem("Drivers", code == 1223
                ? "Driver export was cancelled at the admin prompt."
                : (code == 0 ? "Driver export finished but wrote no drivers. " : $"Driver export didn't finish (pnputil exit code {code}). ") + "Download your network driver to the bundle by hand as a fallback.");
        else ctx.Log($"Exported {infs} driver package(s).");
    }
}
