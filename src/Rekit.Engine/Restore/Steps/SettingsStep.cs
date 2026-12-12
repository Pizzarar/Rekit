using System.Text.Json;
using Rekit.Core.Settings;
using Rekit.Engine.Capture;

namespace Rekit.Engine.Restore.Steps;

/// <summary>Applies the captured Windows settings. Each registry write is logged with its earlier value for Revert.</summary>
public sealed class SettingsStep : RestoreStep
{
    public const string StepId = "settings:windows";
    public SettingsStep() : base(StepId, "Apply Windows settings", Phases.Settings) { }

    public static SettingsCapture? Load(RestoreContext ctx) =>
        ctx.Fs.FileExists(ctx.Bundle.SettingsFile) ? JsonSerializer.Deserialize<SettingsCapture>(ctx.Fs.ReadAllText(ctx.Bundle.SettingsFile), SettingsPart.Json) : null;

    public override string Describe(RestoreContext ctx)
    {
        var cap = Load(ctx);
        if (cap is null) return "Nothing captured.";
        var power = cap.Power is null ? "" : $" Power plan: {cap.Power.ActiveName}.";
        return "Set: " + string.Join(", ", cap.Settings.Select(s => s.Title)) + "." + power + " Each change is logged so Revert can undo it.";
    }

    public override async Task<StepOutcome> RunAsync(RestoreContext ctx, CancellationToken ct)
    {
        var cap = Load(ctx);
        if (cap is null) return StepOutcome.Skipped("No settings in the bundle.");
        int changed = 0, same = 0;
        var problems = new List<string>();
        bool signOut = false, reboot = false;
        foreach (var s in cap.Settings)
        {
            var any = false;
            foreach (var v in s.Values.Where(v => v.Value is not null))
            {
                try
                {
                    if (ctx.SetRegistry(StepId, RegValues.ParseHive(v.Hive), v.Path, v.Name, v.Kind, v.Value!)) any = true;
                }
                catch (Exception ex) { problems.Add($"{s.Title}: {ex.Message}"); }
            }
            if (any) { changed++; signOut |= s.NeedsSignOut; reboot |= s.NeedsReboot; }
            else same++;
        }

        string? power = null;
        if (cap.Power?.ActiveGuid is { } guid)
            power = await ApplyPower(ctx, cap.Power, guid, ct);

        var msg = $"{changed} setting(s) changed, {same} already matched." + (power is null ? "" : " " + power) +
                  (signOut ? " Sign out and back in to see the taskbar and Explorer ones." : "");
        if (problems.Count > 0) return StepOutcome.Failed(msg + " Couldn't set: " + string.Join("; ", problems));
        return StepOutcome.Done(msg, reboot);
    }

    private static async Task<string> ApplyPower(RestoreContext ctx, PowerCapture p, string guid, CancellationToken ct)
    {
        var cur = await ctx.Proc.RunAsync("powercfg.exe", ["/getactivescheme"], TimeSpan.FromMinutes(1), ct);
        var before = SettingsPart.ParseActive(cur.StdOut)?.Guid;
        string target = guid;
        if (p.ExportFile is not null)
        {
            var imp = await ctx.Proc.RunAsync("powercfg.exe", ["/import", ctx.Bundle.Path(p.ExportFile)], TimeSpan.FromMinutes(1), ct);
            var m = SettingsPart.AnyGuid().Match(imp.StdOut);
            if (!imp.Started || imp.ExitCode != 0 || !m.Success) return $"Couldn't import the power plan \"{p.ActiveName}\".";
            target = m.Value.ToLowerInvariant();
        }
        else if (before?.Equals(guid, StringComparison.OrdinalIgnoreCase) == true)
        {
            return $"Power plan already {p.ActiveName}.";
        }
        var set = await ctx.Proc.RunAsync("powercfg.exe", ["/setactive", target], TimeSpan.FromMinutes(1), ct);
        if ((!set.Started || set.ExitCode != 0) && p.BuiltIn)
        {
            // Ultimate/High performance are hidden on many installs; duplicating the built-in scheme unhides a copy.
            var dup = await ctx.Proc.RunAsync("powercfg.exe", ["-duplicatescheme", guid], TimeSpan.FromMinutes(1), ct);
            var m = SettingsPart.AnyGuid().Match(dup.StdOut);
            if (m.Success)
            {
                target = m.Value.ToLowerInvariant();
                set = await ctx.Proc.RunAsync("powercfg.exe", ["/setactive", target], TimeSpan.FromMinutes(1), ct);
            }
        }
        if (!set.Started || set.ExitCode != 0) return $"Couldn't switch the power plan to {p.ActiveName}.";
        ctx.Record(new Change { Type = ChangeType.PowerPlan, Step = StepId, Old = before, New = target });
        return $"Power plan set to {p.ActiveName}.";
    }
}
