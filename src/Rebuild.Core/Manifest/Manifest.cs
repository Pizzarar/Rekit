using System.Text.Json.Serialization;

namespace Rebuild.Core.Manifest;

/// <summary>manifest.json, the source of truth for the bundle (spec §9). Schema 1.</summary>
public sealed class RebuildManifest
{
    public const int CurrentSchema = 1;

    public int Schema { get; set; } = CurrentSchema;
    public string Tool { get; set; } = "Rebuild";
    public string ToolVersion { get; set; } = "";
    public DateTime CapturedAt { get; set; }
    public ManifestMachine Machine { get; set; } = new();
    public string? WingetVersion { get; set; }
    public List<ManifestApp> Apps { get; set; } = new();
    /// <summary>Apps seen but deliberately left out on the review screen.</summary>
    public List<ManifestExcluded> Excluded { get; set; } = new();
    /// <summary>Recipe ids that will run (shipped/user recipes plus generated suggestions).</summary>
    public List<string> Recipes { get; set; } = new();
    public List<ManifestConfig> SuggestedConfigs { get; set; } = new();
    public List<ManifestLibrary> Libraries { get; set; } = new();
    /// <summary>Windows settings to apply. Filled from M4.</summary>
    public List<string> Settings { get; set; } = new();
    public ManifestDrivers Drivers { get; set; } = new();
    public List<ManifestUserFolder> UserFolders { get; set; } = new();
    public List<ManifestFinding> Warnings { get; set; } = new();
}

public sealed class ManifestMachine
{
    public string Name { get; set; } = "";
    public string User { get; set; } = "";
    public string OsBuild { get; set; } = "";
    public string OsDrive { get; set; } = "";
}

public sealed class ManifestApp
{
    /// <summary>winget id for A/B, recipe or slug otherwise.</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Publisher { get; set; }
    public string Tier { get; set; } = "";
    /// <summary>winget, msstore, recipe, manual, portable.</summary>
    public string Source { get; set; } = "";
    /// <summary>Pinned version, or null to install latest.</summary>
    public string? Version { get; set; }
    public string? CapturedVersion { get; set; }
    public string Scope { get; set; } = "unknown";
    public string Category { get; set; } = "app";
    public string? Path { get; set; }
    public string? Link { get; set; }
    public string? Match { get; set; }
    public List<string>? Recipes { get; set; }
}

public sealed class ManifestExcluded
{
    public string Name { get; set; } = "";
    public string? Id { get; set; }
    public string Tier { get; set; } = "";
}

public sealed class ManifestConfig
{
    public string Id { get; set; } = "";
    public string? App { get; set; }
    public string Path { get; set; } = "";
    public bool IsFile { get; set; }
    public long SizeBytes { get; set; }
    public List<string> Exclude { get; set; } = new();
}

public sealed class ManifestLibrary
{
    public string Launcher { get; set; } = "";
    public string Path { get; set; } = "";
    public bool OnOsDrive { get; set; }
    public int GameCount { get; set; }
    public long? SizeBytes { get; set; }
    public string Relink { get; set; } = "";
}

public sealed class ManifestDrivers
{
    public bool Exported { get; set; }
    public int Count { get; set; }
    public List<ManifestDriver> Network { get; set; } = new();
}

public sealed class ManifestDriver
{
    public string Device { get; set; } = "";
    public string? Provider { get; set; }
    public string? Version { get; set; }
    public string? Inf { get; set; }
}

public sealed class ManifestUserFolder
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public long SizeBytes { get; set; }
    public long FileCount { get; set; }
    public string Action { get; set; } = "";
    public bool Include { get; set; }
}

public sealed class ManifestFinding
{
    public string Severity { get; set; } = "";
    public string Area { get; set; } = "";
    public string Message { get; set; } = "";
}
