using System.Text.Json.Serialization;

namespace Rekit.Core.Manifest;

/// <summary>manifest.json, the source of truth for the bundle (spec §9). Schema 1.</summary>
public sealed class RekitManifest
{
    public const int CurrentSchema = 2;

    public int Schema { get; set; } = CurrentSchema;
    public string Tool { get; set; } = "Rekit";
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
    /// <summary>Files and folders (tokenized paths) left out of the bundle's copies on the cleanup view.</summary>
    public List<string> SkipPaths { get; set; } = new();
    public List<ManifestFinding> Warnings { get; set; } = new();
    /// <summary>What the bundle build copied, downloaded and exported (M2+). Null for an M1 scan-only bundle.</summary>
    public BundleInfo? Bundle { get; set; }
}

public sealed class ManifestMachine
{
    public string Name { get; set; } = "";
    public string User { get; set; } = "";
    public string OsBuild { get; set; } = "";
    public string OsDrive { get; set; } = "";
    /// <summary>Token to path on the old install (%USERPROFILE% = C:\Users\aub ...), for rewriting paths inside configs.</summary>
    public Dictionary<string, string> Paths { get; set; } = new();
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
    /// <summary>Set when Rekit left it out by itself, e.g. "Installed by Visual Studio ...".</summary>
    public string? Reason { get; set; }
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

public sealed class BundleInfo
{
    public DateTime BuiltAt { get; set; }
    public string ToolVersion { get; set; } = "";
    public List<BundledInstaller> Installers { get; set; } = new();
    public List<BundledPortable> Portable { get; set; } = new();
    public List<BundledConfig> Configs { get; set; } = new();
    public List<BundledUserFolder> UserData { get; set; } = new();
    /// <summary>Tier D installers found in Downloads and copied so the checklist links still work after the wipe.</summary>
    public List<string> ManualInstallers { get; set; } = new();
    public bool DriversExported { get; set; }
    public int DriverInfCount { get; set; }
    /// <summary>Bundle-relative settings capture (settings\settings.json).</summary>
    public string? SettingsFile { get; set; }
    public string? NvidiaFile { get; set; }
    public string? NvidiaDriverVersion { get; set; }
    public int NvidiaSettingCount { get; set; }
    public OsDiskInfo? OsDisk { get; set; }
    /// <summary>What's on the OS drive but not in the bundle, one line each, for the checklist.</summary>
    public List<string> NotCopied { get; set; } = new();
    public bool AutounattendWritten { get; set; }
    /// <summary>The password-encrypted Firefox profile backup, when one was made.</summary>
    public BundledFirefox? Firefox { get; set; }
    /// <summary>Bundle-relative priority list (priority.json): apps installed first on restore.</summary>
    public string? PriorityFile { get; set; }
    public List<ManifestFinding> Problems { get; set; } = new();
}

public sealed class BundledFirefox
{
    /// <summary>Bundle-relative path of the .rekitsec file.</summary>
    public string File { get; set; } = "";
    public string ProfileName { get; set; } = "";
    public int Files { get; set; }
    public long Bytes { get; set; }
    /// <summary>Files that couldn't be read at capture (left out of the backup).</summary>
    public List<string> Unreadable { get; set; } = new();
    public DateTime CapturedAt { get; set; }
}

public sealed class BundledInstaller
{
    public string AppId { get; set; } = "";
    public string Name { get; set; } = "";
    public string RecipeId { get; set; } = "";
    /// <summary>Bundle-relative path, e.g. installers\nvidia-driver\setup.exe.</summary>
    public string File { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string? Args { get; set; }
    public string Scope { get; set; } = "machine";
    /// <summary>"url" (downloaded, hash pinned in the recipe) or "local" (found on this PC, hash taken at capture).</summary>
    public string Source { get; set; } = "url";
    /// <summary>Glob against uninstall DisplayName used to skip it when already installed.</summary>
    public string? DetectName { get; set; }
}

public sealed class BundledPortable
{
    public string AppId { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Original folder, tokenized when it was under the profile.</summary>
    public string Path { get; set; } = "";
    /// <summary>Bundle-relative copy, or null when the folder is on a drive the reinstall keeps.</summary>
    public string? BundleDir { get; set; }
    public long Files { get; set; }
    public long Bytes { get; set; }
}

public sealed class BundledConfig
{
    public string RecipeId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Dir { get; set; } = "";
    public int Items { get; set; }
    /// <summary>Set when capture skipped the recipe (app was running, nothing found).</summary>
    public string? Skipped { get; set; }
}

public sealed class BundledUserFolder
{
    public string Name { get; set; } = "";
    public string Dir { get; set; } = "";
    public long Files { get; set; }
    public long Bytes { get; set; }
    public bool Verified { get; set; }
}

public sealed class OsDiskInfo
{
    /// <summary>Other drive letters on the same physical disk ("D:"). Deleting all of that disk's partitions would erase them.</summary>
    public List<string> OtherDrives { get; set; } = new();
    public int? Number { get; set; }
    public string? Model { get; set; }
    public long? SizeBytes { get; set; }
    public string? Serial { get; set; }
    public string? Bus { get; set; }
}
