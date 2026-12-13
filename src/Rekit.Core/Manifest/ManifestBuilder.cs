using Rekit.Core.Models;
using Rekit.Core.Paths;

namespace Rekit.Core.Manifest;

public static class ManifestBuilder
{
    public static RekitManifest Build(ScanResult scan, PathTokens tokens, string toolVersion, IEnumerable<string>? recipeIds = null)
    {
        var m = new RekitManifest
        {
            ToolVersion = toolVersion,
            CapturedAt = scan.CapturedAtUtc,
            WingetVersion = scan.WingetVersion,
            Machine = new ManifestMachine
            {
                Name = scan.Machine.Name,
                User = scan.Machine.User,
                OsBuild = scan.Machine.OsBuild,
                OsDrive = scan.Machine.OsDrive,
                Paths = tokens.ToDictionary(),
            },
        };

        // Runtimes first: restore installs them before anything else (spec §10).
        foreach (var a in scan.Apps.OrderBy(a => a.Category == AppCategory.Runtime ? 0 : 1).ThenBy(a => a.Tier).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (!a.Include)
            {
                m.Excluded.Add(new ManifestExcluded { Name = a.Name, Id = a.WingetId, Tier = a.Tier.ToString(), Reason = a.ExcludedReason });
                continue;
            }
            m.Apps.Add(new ManifestApp
            {
                Id = a.Tier is Tier.A or Tier.B && a.WingetId is not null ? a.WingetId : a.Key,
                Name = a.Name,
                Publisher = a.Publisher,
                Tier = a.Tier.ToString(),
                Source = a.Tier switch
                {
                    Tier.A => "winget",
                    Tier.B => "msstore",
                    Tier.C => "recipe",
                    Tier.E => "portable",
                    _ => "manual",
                },
                Version = a.PinVersion ? a.Version : null,
                CapturedVersion = a.Version,
                Scope = a.Scope.ToString().ToLowerInvariant(),
                Category = a.Category switch
                {
                    AppCategory.Runtime => "runtime",
                    AppCategory.StoreApp => "store",
                    AppCategory.Portable => "portable",
                    AppCategory.DriverPackage => "driver-package",
                    _ => "app",
                },
                Path = a.Tier == Tier.E && a.InstallLocation is not null ? a.InstallLocation : null,
                Link = a.Tier == Tier.D ? ManualLink(a) : null,
                Match = a.Match == MatchConfidence.None ? null : $"{a.Match.ToString().ToLowerInvariant()} ({a.MatchMethod})",
                Recipes = a.Recipes.Count > 0 ? a.Recipes.ToList() : null,
            });
        }

        var recipes = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in scan.Apps.Where(a => a.Include)) foreach (var r in a.Recipes) recipes.Add(r);
        if (recipeIds is not null) foreach (var r in recipeIds) recipes.Add(r);
        foreach (var c in scan.ConfigSuggestions.Where(c => c.Include && c.CoveredByRecipe is null)) recipes.Add(c.Id);
        m.Recipes = recipes.ToList();

        m.SuggestedConfigs = scan.ConfigSuggestions
            .Where(c => c.Include)
            .Select(c => new ManifestConfig
            {
                Id = c.Id,
                App = c.AppName,
                Path = c.TokenPath,
                IsFile = c.IsFile,
                SizeBytes = c.SizeBytes,
                Exclude = c.Excludes.ToList(),
            }).ToList();

        m.Libraries = scan.Libraries.Select(l => new ManifestLibrary
        {
            Launcher = l.Launcher,
            Path = l.Path,
            OnOsDrive = l.OnOsDrive,
            GameCount = l.GameCount,
            SizeBytes = l.SizeBytes,
            Relink = l.Relink,
        }).ToList();

        m.Drivers = new ManifestDrivers
        {
            Exported = false,
            Count = scan.Drivers.Count,
            Network = scan.Drivers.Where(d => d.IsNetwork).Select(d => new ManifestDriver
            {
                Device = d.DeviceName,
                Provider = d.Provider,
                Version = d.Version,
                Inf = d.InfName,
            }).ToList(),
        };

        m.UserFolders = scan.UserFolders.Select(u => new ManifestUserFolder
        {
            Name = u.Name,
            Path = tokens.Tokenize(u.Path),
            SizeBytes = u.SizeBytes,
            FileCount = u.FileCount,
            Action = u.Action,
            Include = u.Include,
        }).ToList();

        m.SkipPaths = scan.BigItems.Where(b => b.CopiedByRekit && !b.Include).Select(b => tokens.Tokenize(b.Path)).ToList();

        m.Warnings = scan.Findings
            .Where(f => f.Severity != Severity.Info)
            .Select(f => new ManifestFinding { Severity = f.Severity.ToString().ToLowerInvariant(), Area = f.Area, Message = f.Message })
            .ToList();

        return m;
    }

    /// <summary>Where to get a manual (Tier D) app back: its own web page, else a web search for its download.</summary>
    public static string ManualLink(AppEntry a) =>
        a.HelpLink ?? "https://www.bing.com/search?q=" + Uri.EscapeDataString($"{a.Name} {a.Publisher} download".Replace("  ", " ").Trim());
}
