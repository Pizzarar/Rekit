using System.Text.Json;
using System.Text.RegularExpressions;
using Rekit.Core.Settings;
using Rekit.Engine.Bundle;

namespace Rekit.Engine.Capture;

/// <summary>Reads the catalogue's Windows settings and the active power plan into settings\settings.json.</summary>
public sealed partial class SettingsPart : IBundlePart
{
    public static readonly HashSet<string> BuiltInPlans = new(StringComparer.OrdinalIgnoreCase)
    {
        "381b4222-f694-41f0-9685-ff5bb260df2e", // Balanced
        "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", // High performance
        "a1841308-3541-4fab-bc81-f71556f20b4a", // Power saver
        "e9a42b02-d5df-448d-aa00-03f14749eb61", // Ultimate Performance
    };

    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string Name => "Capture Windows settings";
    public bool Enabled(BundleContext ctx) => ctx.Options.CaptureSettings;

    public async Task RunAsync(BundleContext ctx, CancellationToken ct)
    {
        var cap = new SettingsCapture();
        foreach (var def in SettingsCatalog.All)
        {
            var s = new CapturedSetting { Id = def.Id, Title = def.Title, NeedsReboot = def.NeedsReboot, NeedsSignOut = def.NeedsSignOut };
            foreach (var v in def.Values)
                s.Values.Add(new CapturedValue
                {
                    Hive = RegValues.HiveName(v.Hive), Path = v.Path, Name = v.Name, Kind = v.Kind,
                    Value = RegValues.ToText(ctx.Reg.GetValue(v.Hive, RegView.Registry64, v.Path, v.Name)),
                });
            if (s.Values.Any(v => v.Value is not null)) cap.Settings.Add(s);
        }

        var r = await ctx.Proc.RunAsync("powercfg.exe", ["/getactivescheme"], TimeSpan.FromMinutes(1), ct);
        if (r.Started && r.ExitCode == 0 && ParseActive(r.StdOut) is { } active)
        {
            cap.Power = new PowerCapture { ActiveGuid = active.Guid, ActiveName = active.Name, BuiltIn = BuiltInPlans.Contains(active.Guid) };
            if (!cap.Power.BuiltIn)
            {
                var file = ctx.Bundle.Path(@"settings\powerplan.pow");
                ctx.Fs.EnsureParent(file);
                // powercfg refuses to export over an existing file (a second build into the same bundle), and can
                // fail on some bundle drives; clear the old file, then fall back to the local temp folder and copy.
                if (ctx.Fs.FileExists(file)) ctx.Fs.DeleteFile(file);
                var e = await ctx.Proc.RunAsync("powercfg.exe", ["/export", file, active.Guid], TimeSpan.FromMinutes(1), ct);
                if (!(e.Started && e.ExitCode == 0 && ctx.Fs.FileExists(file)))
                {
                    var tmp = PathUtil.Combine(ctx.Sys.LocalAppData, @"Temp\rekit-powerplan-" + Guid.NewGuid().ToString("N")[..8] + ".pow");
                    var e2 = await ctx.Proc.RunAsync("powercfg.exe", ["/export", tmp, active.Guid], TimeSpan.FromMinutes(1), ct);
                    if (e2.Started && e2.ExitCode == 0 && ctx.Fs.FileExists(tmp))
                    {
                        ctx.Fs.CopyFile(tmp, file, overwrite: true);
                        try { ctx.Fs.DeleteFile(tmp); } catch { }
                    }
                    else e = e2;
                }
                if (ctx.Fs.FileExists(file)) cap.Power.ExportFile = ctx.Bundle.Relative(file);
                else
                {
                    var why = (e.StdErr + " " + e.StdOut).Trim();
                    ctx.Problem("Settings", $"Couldn't export the power plan \"{active.Name}\" (powercfg exit {e.ExitCode}{(why.Length > 0 ? ": " + (why.Length > 200 ? why[..200] : why) : "")}); it's on the checklist instead.");
                }
            }
        }

        ctx.Fs.WriteAllText(ctx.Bundle.SettingsFile, JsonSerializer.Serialize(cap, Json));
        ctx.Info.SettingsFile = ctx.Bundle.Relative(ctx.Bundle.SettingsFile);
        ctx.Manifest.Settings = cap.Settings.Select(s => s.Id).ToList();
        if (cap.Power is not null) ctx.Manifest.Settings.Add("powerPlan");
    }

    [GeneratedRegex(@"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s*\(([^)]*)\)")]
    private static partial Regex GuidRx();

    /// <summary>"Power Scheme GUID: 381b...  (Balanced)" in any display language.</summary>
    public static (string Guid, string Name)? ParseActive(string output)
    {
        var m = GuidRx().Match(output);
        return m.Success ? (m.Groups[1].Value.ToLowerInvariant(), m.Groups[2].Value.Trim()) : null;
    }

    [GeneratedRegex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    public static partial Regex AnyGuid();
}
