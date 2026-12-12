using Rekit.Core.Settings;

namespace Rekit.Engine.Restore;

public sealed record RevertResult(int Reverted, List<string> Problems);

/// <summary>Undoes everything in restore\changes.json, newest first (spec §12 "Revert settings").</summary>
public static class Reverter
{
    public static async Task<RevertResult> RevertAsync(RestoreContext ctx, CancellationToken ct = default)
    {
        var log = ctx.Changes;
        var n = 0;
        var problems = new List<string>();
        foreach (var c in Enumerable.Reverse(log.Changes).Where(c => !c.Reverted).ToList())
        {
            try
            {
                switch (c.Type)
                {
                    case ChangeType.Registry:
                        var hive = RegValues.ParseHive(c.Hive!);
                        if (c.OldValue is null) ctx.Reg.DeleteValue(hive, RegView.Registry64, c.Path!, c.Name!);
                        else ctx.Reg.SetValue(hive, RegView.Registry64, c.Path!, c.Name!, RegValues.FromText(c.OldValue, c.OldKind ?? c.NewKind ?? RegKind.String), c.OldKind ?? c.NewKind ?? RegKind.String);
                        break;
                    case ChangeType.PowerPlan:
                        if (c.Old is not null) await ctx.Proc.RunAsync("powercfg.exe", ["/setactive", c.Old], TimeSpan.FromMinutes(1), ct);
                        break;
                    case ChangeType.KnownFolder:
                        if (c.Old is not null) ctx.Platform.SetKnownFolder(c.Name!, c.Old);
                        break;
                    case ChangeType.Nvidia:
                        if (c.Old is not null)
                        {
                            if (!ctx.Nvidia.IsAvailable) throw new InvalidOperationException("the NVIDIA driver isn't available");
                            ctx.Nvidia.LoadDatabase(c.Old);
                        }
                        break;
                }
                c.Reverted = true;
                n++;
            }
            catch (Exception ex)
            {
                problems.Add($"{c.Type} {c.Name ?? c.Path ?? c.New}: {ex.Message}");
            }
        }
        ctx.Fs.WriteAllText(ctx.Bundle.ChangeLog, log.Serialize());
        return new RevertResult(n, problems);
    }
}
