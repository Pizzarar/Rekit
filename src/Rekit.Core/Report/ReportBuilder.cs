using Rekit.Core.Models;
using Rekit.Core.Text;

namespace Rekit.Core.Report;

public sealed record ReportStats(int Included, int Auto, int Manual, int Excluded, double AutoPercent);

public static class ReportBuilder
{
    public static ReportStats Stats(ScanResult scan)
    {
        var inc = scan.Apps.Where(a => a.Include).ToList();
        var auto = inc.Count(a => a.Tier != Tier.D);
        var manual = inc.Count - auto;
        return new ReportStats(inc.Count, auto, manual, scan.Apps.Count - inc.Count, inc.Count == 0 ? 0 : 100.0 * auto / inc.Count);
    }

    public static ReportDocument Build(ScanResult scan)
    {
        var doc = new ReportDocument { Title = $"Rekit inventory: {scan.Machine.Name}" };
        var s = Stats(scan);
        doc.P($"Captured {scan.CapturedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm} on `{scan.Machine.Name}` as `{scan.Machine.User}`, Windows build {scan.Machine.OsBuild}, OS drive {scan.Machine.OsDrive}. winget {scan.WingetVersion ?? "not found"}. This scan is read-only: nothing on this PC was changed.");

        doc.H2("Summary");
        var byTier = scan.Apps.Where(a => a.Include).GroupBy(a => a.Tier).ToDictionary(g => g.Key, g => g.Count());
        doc.Table(["", "Count"], new[]
        {
            new[] { "Apps included", s.Included.ToString() },
            new[] { "Reinstall automatically (A, B, C, E)", $"{s.Auto} ({s.AutoPercent:0}%)" },
            new[] { "Tier A: winget", byTier.GetValueOrDefault(Tier.A).ToString() },
            new[] { "Tier B: Microsoft Store", byTier.GetValueOrDefault(Tier.B).ToString() },
            new[] { "Tier C: recipe installer", byTier.GetValueOrDefault(Tier.C).ToString() },
            new[] { "Tier D: manual", byTier.GetValueOrDefault(Tier.D).ToString() },
            new[] { "Tier E: portable folder", byTier.GetValueOrDefault(Tier.E).ToString() },
            new[] { "Excluded on review", s.Excluded.ToString() },
            new[] { "Matches to confirm", scan.Apps.Count(a => a.Include && a.Match == MatchConfidence.Likely).ToString() },
            new[] { "Game libraries", scan.Libraries.Count.ToString() },
            new[] { "Third-party drivers", scan.Drivers.Count.ToString() },
            new[] { "Config folders suggested (ticked)", $"{scan.ConfigSuggestions.Count} ({scan.ConfigSuggestions.Count(c => c.Include)})" },
        });
        if (s.Included > 0)
            doc.P(s.AutoPercent >= 90
                ? "The spec target is at least 90% automatic. This PC meets it."
                : $"The spec target is at least 90% automatic. This PC is at {s.AutoPercent:0}%. Confirming likely matches, adding recipes, or excluding apps you don't need raises it.");

        var warnings = scan.Findings.Where(f => f.Severity != Severity.Info).ToList();
        if (warnings.Count > 0)
        {
            doc.H2("Warnings");
            doc.Bullets(warnings.Select(w => $"**{w.Area}**: {w.Message}"));
        }

        var manual = scan.Apps.Where(a => a.Include && a.Tier == Tier.D).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
        doc.H2("Manual reinstalls (Tier D)");
        doc.Checklist(manual.Select(a =>
        {
            var showVersion = a.Version is not null && !a.Name.Contains(a.Version, StringComparison.OrdinalIgnoreCase);
            var line = $"{a.Name}{(showVersion ? " " + a.Version : "")}{(a.Publisher is null ? "" : $" ({a.Publisher})")}";
            if (a.Recipes.Count > 0) line += $". Settings recipe: {string.Join(", ", a.Recipes)}";
            line += $": {Rekit.Core.Manifest.ManifestBuilder.ManualLink(a)}";
            if (a.LocalInstallers.Count > 0) line += $". Installer in Downloads: `{a.LocalInstallers[0]}`";
            if (a.Category == AppCategory.DriverPackage) line += ". Install fresh from the vendor.";
            return line;
        }));
        if (manual.Count == 0) doc.P("None.");

        var likely = scan.Apps.Where(a => a.Include && a.Match == MatchConfidence.Likely).ToList();
        if (likely.Count > 0)
        {
            doc.H2("Matches to confirm");
            doc.P("These were matched by name, not by winget itself. Confirm or correct them on the review screen; your answers are saved to matches.json for next time.");
            doc.Table(["Installed as", "Publisher", "Matched winget id", "Score", "How"],
                likely.Select(a => new[] { a.Name, a.Publisher ?? "", a.WingetId ?? "", $"{a.MatchScore:0.00}", a.MatchMethod ?? "" }));
        }

        doc.H2("Apps");
        doc.Table(["Name", "Version", "Publisher", "Tier", "Source / id", "Last opened", "Size", "Pin", "Notes"],
            scan.Apps.Where(a => a.Include)
                .OrderBy(a => a.Category == AppCategory.Runtime ? 0 : 1).ThenBy(a => a.Tier).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .Select(a => new[]
                {
                    a.Name, a.Version ?? "", a.Publisher ?? "", a.Tier.ToString(),
                    a.Tier switch
                    {
                        Tier.A or Tier.B => $"`{a.WingetId}`{(a.Match == MatchConfidence.Likely ? " (to confirm)" : "")}",
                        Tier.E => $"`{a.InstallLocation}`",
                        Tier.C => "recipe " + string.Join(", ", a.Recipes),
                        _ => "",
                    },
                    a.LastUsedUtc is null ? "unknown" : Format.Date(a.LastUsedUtc),
                    Format.Bytes(a.SizeBytes),
                    a.PinVersion ? "yes" : "",
                    string.Join("; ", a.Recipes.Select(r => "recipe " + r).Concat(a.Notes).Concat(a.Category == AppCategory.Runtime ? ["runtime, installed first"] : [])),
                }));

        var excluded = scan.Apps.Where(a => !a.Include).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (excluded.Count > 0)
        {
            doc.H3("Excluded");
            doc.Bullets(excluded.Select(a => $"{a.Name} ({a.Tier})" + (a.ExcludedReason is null ? "" : ": " + a.ExcludedReason)));
        }

        CleanupSection(doc, scan);

        doc.H2("Game libraries");
        doc.Table(["Launcher", "Path", "Games", "Size", "Re-link", "Note"],
            scan.Libraries.Select(l => new[]
            {
                l.Launcher, $"`{l.Path}`", l.GameCount.ToString(), Format.Bytes(l.SizeBytes), l.Relink,
                l.OnOsDrive ? "On the OS drive: these games will be wiped" : "",
            }));

        doc.H2("Config folders (recipe suggester)");
        doc.P("Ticked items are under 200 MB and changed in the last 90 days. Caches, logs, crash dumps and browser credential stores are left out automatically. Ticked items are saved as generic recipes when you save.");
        doc.Table(["Include", "App", "Path", "Size", "Changed", "Why"],
            scan.ConfigSuggestions.OrderByDescending(c => c.Include).ThenByDescending(c => c.Score).Select(c => new[]
            {
                c.Include ? "yes" : "",
                c.AppName ?? "",
                $"`{c.TokenPath}`",
                Format.Bytes(c.SizeBytes) + (c.ExcludedBytes > 0 ? $" (+{Format.Bytes(c.ExcludedBytes)} skipped)" : ""),
                Format.Date(c.LastModifiedUtc),
                c.CoveredByRecipe is not null ? $"covered by recipe {c.CoveredByRecipe}" : c.MatchReason,
            }));

        doc.H2("User folders");
        doc.Table(["Folder", "Path", "Size", "Files", "Plan (M3)"],
            scan.UserFolders.Select(u => new[] { u.Name, $"`{u.Path}`", Format.Bytes(u.SizeBytes), u.FileCount.ToString("N0"), u.Action }));

        doc.H2("Third-party drivers");
        doc.P("Exported with pnputil in M2. Network drivers matter most: Rekit installs them first if the new install has no network. GPU and chipset drivers are installed fresh from the vendor instead.");
        doc.Table(["Device", "Class", "Provider", "Version", "INF"],
            scan.Drivers.OrderByDescending(d => d.IsNetwork).ThenBy(d => d.DeviceClass).ThenBy(d => d.DeviceName)
                .Select(d => new[] { d.DeviceName + (d.IsNetwork ? " (network)" : ""), d.DeviceClass ?? "", d.Provider ?? "", d.Version ?? "", d.InfName ?? "" }));

        doc.H2("Drives");
        doc.Table(["Drive", "Type", "Format", "Label", "Free", "Total"],
            scan.Drives.Select(d => new[] { d.Name + (d.IsOsDrive ? " (OS)" : ""), d.Type, d.Format ?? "", d.Label ?? "", Format.Bytes(d.FreeBytes), Format.Bytes(d.TotalBytes) }));

        var info = scan.Findings.Where(f => f.Severity == Severity.Info).ToList();
        if (info.Count > 0)
        {
            doc.H2("Scan notes");
            doc.Bullets(info.Select(f => $"{f.Area}: {f.Message}"));
        }
        return doc;
    }

    /// <summary>Apps not opened lately, big files and folders on the OS drive, and what the bundle leaves out.</summary>
    public static void CleanupSection(ReportDocument doc, ScanResult scan)
    {
        var unused = scan.Apps.Where(a => a.Unused).OrderBy(a => a.LastUsedUtc).ToList();
        if (unused.Count == 0 && scan.BigItems.Count == 0) return;
        doc.H2("Cleanup");
        doc.P("Only the OS drive is wiped, so only it is looked at. Rekit never deletes anything here: unticking only keeps a copy out of the bundle.");
        if (unused.Count > 0)
        {
            doc.H3("Apps not opened lately");
            doc.Table(["App", "Last opened", "From", "Reinstalled?"],
                unused.Select(a => new[] { a.Name, Format.Date(a.LastUsedUtc), a.LastUsedSource ?? "", a.Include ? "yes (kept)" : "no, left out" }));
        }
        var known = scan.Apps.Count(a => a.LastUsedUtc is not null);
        doc.P($"Last opened is known for {known} of {scan.Apps.Count} apps; the rest show \"unknown\" and are never left out for it.");
        if (scan.BigItems.Count > 0)
        {
            var left = scan.BigItems.Where(b => b.CopiedByRekit && !b.Include).ToList();
            doc.H3("Biggest files and folders");
            if (left.Count > 0) doc.P($"{left.Count} item(s) ({Format.Bytes(left.Sum(b => b.SizeBytes))}) are left out of the bundle.");
            doc.Table(["Path", "Size", "Changed", "What happens", "Note"],
                scan.BigItems.Select(b => new[]
                {
                    $"`{b.Path}`" + (b.IsFolder ? "\\" : ""),
                    Format.Bytes(b.SizeBytes),
                    Format.Date(b.LastWriteUtc),
                    b.CopiedByRekit && !b.Include ? "Left out of the bundle" : b.WhatHappens,
                    b.Hint ?? "",
                }));
        }
    }
}
