using System.Text.Json;
using Rekit.Core.Nvidia;
using Rekit.Engine.Bundle;
using Rekit.Engine.Nvidia;

namespace Rekit.Engine.Capture;

/// <summary>
/// NVIDIA Control Panel "Manage 3D settings": every setting changed from the driver default, global and per program,
/// read through NvAPI (read-only). Also keeps a whole-database backup and a Profile Inspector .nip as fallbacks.
/// </summary>
public sealed class NvidiaPart : IBundlePart
{
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string Name => "Capture NVIDIA settings";
    public bool Enabled(BundleContext ctx) => ctx.Options.CaptureNvidia;

    public Task RunAsync(BundleContext ctx, CancellationToken ct)
    {
        if (!ctx.Nvidia.IsAvailable)
        {
            ctx.Log("No NVIDIA driver found; skipping NVIDIA settings.");
            return Task.CompletedTask;
        }
        var cap = ctx.Nvidia.ExportCustomized();
        ctx.Fs.EnsureParent(ctx.Bundle.NvidiaFile);
        ctx.Fs.WriteAllText(ctx.Bundle.NvidiaFile, JsonSerializer.Serialize(cap, Json));
        ctx.Fs.WriteAllText(ctx.Bundle.NvidiaNip, NipWriter.Write(cap));
        try { ctx.Nvidia.SaveDatabase(ctx.Bundle.NvidiaFullBackup); }
        catch (Exception ex) { ctx.Log($"NVIDIA full backup skipped: {ex.Message}"); }

        ctx.Info.NvidiaFile = ctx.Bundle.Relative(ctx.Bundle.NvidiaFile);
        ctx.Info.NvidiaDriverVersion = cap.DriverVersion;
        ctx.Info.NvidiaSettingCount = cap.Profiles.Sum(p => p.Settings.Count);
        var global = cap.Profiles.FirstOrDefault(p => p.IsBase)?.Settings.Count ?? 0;
        ctx.Log($"NVIDIA: {global} global setting(s), {cap.Profiles.Count(p => !p.IsBase)} program profile(s) with changes.");
        if (cap.SkippedBinary > 0)
            ctx.Problem("NVIDIA", $"{cap.SkippedBinary} NVIDIA setting(s) hold binary data and can't be carried over; check them by hand after the restore.", "info");
        return Task.CompletedTask;
    }
}
