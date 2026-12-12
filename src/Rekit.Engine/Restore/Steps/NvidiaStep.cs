using System.Text.Json;
using Rekit.Core.Nvidia;
using Rekit.Engine.Capture;

namespace Rekit.Engine.Restore.Steps;

/// <summary>
/// Writes the captured NVIDIA 3D settings into the freshly installed driver, setting by setting (never a raw database
/// copy across driver versions). Waits (Deferred) until the driver is installed.
/// </summary>
public sealed class NvidiaStep : RestoreStep
{
    public const string StepId = "nvidia:drs";
    public NvidiaStep() : base(StepId, "Restore NVIDIA Control Panel 3D settings", Phases.Nvidia) { }

    public static NvidiaCapture? Load(RestoreContext ctx) =>
        ctx.Fs.FileExists(ctx.Bundle.NvidiaFile) ? JsonSerializer.Deserialize<NvidiaCapture>(ctx.Fs.ReadAllText(ctx.Bundle.NvidiaFile), NvidiaPart.Json) : null;

    public override string Describe(RestoreContext ctx)
    {
        var cap = Load(ctx);
        if (cap is null) return "Nothing captured.";
        var g = cap.Profiles.FirstOrDefault(p => p.IsBase)?.Settings.Count ?? 0;
        return $"Back up the new driver's settings, then apply {g} global setting(s) and {cap.Profiles.Count(p => !p.IsBase)} program profile(s) captured on driver {cap.DriverVersion}.";
    }

    public override Task<StepOutcome> RunAsync(RestoreContext ctx, CancellationToken ct)
    {
        var cap = Load(ctx);
        if (cap is null) return Task.FromResult(StepOutcome.Skipped("No NVIDIA settings in the bundle."));
        if (!ctx.Nvidia.IsAvailable)
            return Task.FromResult(StepOutcome.Deferred("Waiting for the NVIDIA driver. Install it (or let Windows Update finish), restart, and Rekit picks this up."));

        var backup = ctx.Bundle.NvidiaBeforeRestore;
        if (!ctx.Fs.FileExists(backup))
        {
            ctx.Fs.EnsureParent(backup);
            try { ctx.Nvidia.SaveDatabase(backup); }
            catch (Exception ex) { return Task.FromResult(StepOutcome.Failed("Couldn't back up the driver's current settings, so nothing was changed.", ex.Message)); }
            ctx.Record(new Change { Type = ChangeType.Nvidia, Step = StepId, Old = backup, New = ctx.Bundle.Relative(ctx.Bundle.NvidiaFile) });
        }

        var r = ctx.Nvidia.Apply(cap);
        var version = cap.DriverVersion is not null && ctx.Nvidia.DriverVersion is not null && cap.DriverVersion != ctx.Nvidia.DriverVersion
            ? $" (captured on {cap.DriverVersion}, now {ctx.Nvidia.DriverVersion})" : "";
        var msg = $"{r.Applied} setting(s) applied, {r.Unchanged} already matched" +
                  (r.ProfilesCreated > 0 ? $", {r.ProfilesCreated} profile(s) recreated" : "") + version + ".";
        if (r.Problems.Count == 0) return Task.FromResult(StepOutcome.Done(msg));
        var detail = string.Join(Environment.NewLine, r.Problems);
        return Task.FromResult(r.Applied + r.Unchanged == 0
            ? StepOutcome.Failed("NVIDIA settings weren't applied.", detail)
            : new StepOutcome(StepStatus.Done, msg + $" {r.Problems.Count} item(s) need a look; see the details.", detail));
    }
}
