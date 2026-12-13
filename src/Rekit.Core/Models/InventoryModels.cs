namespace Rekit.Core.Models;

/// <summary>One installed program, as found in the registry uninstall keys, winget export, the Store or a portable folder.</summary>
public sealed class AppEntry
{
    /// <summary>Stable key: winget id when known, otherwise a slug of name + publisher.</summary>
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Publisher { get; set; }
    public string? Version { get; set; }
    public string? InstallLocation { get; set; }
    public InstallScope Scope { get; set; }
    public AppCategory Category { get; set; } = AppCategory.App;

    /// <summary>Where we saw it: "registry:HKLM64", "registry:HKLM32", "registry:HKCU", "winget-export", "appx", "portable".</summary>
    public List<string> FoundIn { get; set; } = new();

    public string? WingetId { get; set; }
    /// <summary>"winget" or "msstore" when matched.</summary>
    public string? WingetSource { get; set; }
    public MatchConfidence Match { get; set; }
    /// <summary>0..1 score of the best automatic match, for display.</summary>
    public double MatchScore { get; set; }
    /// <summary>How the match was made: "winget list", "export id heuristic", "winget search", "saved match".</summary>
    public string? MatchMethod { get; set; }

    /// <summary>Recipe ids (config recipes and/or installer recipes) that match this app.</summary>
    public List<string> Recipes { get; set; } = new();
    /// <summary>True when a matched recipe carries an installer (Tier C).</summary>
    public bool HasInstallerRecipe { get; set; }

    public Tier Tier { get; set; } = Tier.D;
    public bool Include { get; set; } = true;
    /// <summary>Why Rekit left the app out by itself (a component another app reinstalls), if it did.</summary>
    public string? ExcludedReason { get; set; }
    public bool PinVersion { get; set; }

    public string? HelpLink { get; set; }
    public string? PackageFamilyName { get; set; }
    public long? SizeBytes { get; set; }
    public bool? OnOsDrive { get; set; }
    /// <summary>Installers in Downloads whose file name looks like this app (Tier D help).</summary>
    public List<string> LocalInstallers { get; set; } = new();
    public List<string> Notes { get; set; } = new();

    /// <summary>A program file of this app found outside InstallLocation (the uninstaller's folder), to look up when it was last run.</summary>
    public string? ProgramDirHint { get; set; }
    /// <summary>When the app was last opened, from Windows' own launch history. Null when there's no evidence either way.</summary>
    public DateTime? LastUsedUtc { get; set; }
    /// <summary>Where <see cref="LastUsedUtc"/> came from ("Start menu and Explorer history", "Windows Prefetch").</summary>
    public string? LastUsedSource { get; set; }
    /// <summary>Not opened for longer than the unused cut-off (90 days by default).</summary>
    public bool Unused { get; set; }
}

/// <summary>A big file or folder on the OS drive, for the cleanup view. Rekit never deletes it; Include only decides whether a copy goes into the bundle.</summary>
public sealed class BigItem
{
    public string Path { get; set; } = "";
    public bool IsFolder { get; set; }
    public long SizeBytes { get; set; }
    public long FileCount { get; set; }
    public DateTime? LastWriteUtc { get; set; }
    /// <summary>Downloads, Documents, AppData (Local), ProgramData, Windows.old, Other on C: ...</summary>
    public string Area { get; set; } = "";
    /// <summary>True when the bundle would copy it (inside a ticked user folder or config folder).</summary>
    public bool CopiedByRekit { get; set; }
    /// <summary>Only matters when <see cref="CopiedByRekit"/>: false keeps it out of the bundle.</summary>
    public bool Include { get; set; }
    /// <summary>What happens to it: "Copied with Documents", "Not copied: the reset wipes it" ...</summary>
    public string WhatHappens { get; set; } = "";
    /// <summary>Why it may not be worth keeping: an installer or disk image, a cache, left over from an app that's gone.</summary>
    public string? Hint { get; set; }
    /// <summary>An AppData or ProgramData folder that no installed app matches.</summary>
    public bool Leftover { get; set; }
}

public sealed class LibraryEntry
{
    /// <summary>steam, epic, gog, ea, battlenet, ubisoft, xbox.</summary>
    public string Launcher { get; set; } = "";
    public string Path { get; set; } = "";
    public bool OnOsDrive { get; set; }
    public int GameCount { get; set; }
    public long? SizeBytes { get; set; }
    public List<string> Games { get; set; } = new();
    /// <summary>Install folder of each game, used to keep games out of the reinstall list.</summary>
    public List<string> GamePaths { get; set; } = new();
    /// <summary>Full / Semi-automatic / Guided / Checklist only (spec §7).</summary>
    public string Relink { get; set; } = "";
}

public sealed class DriverEntry
{
    public string DeviceName { get; set; } = "";
    public string? Provider { get; set; }
    public string? Version { get; set; }
    public string? InfName { get; set; }
    public string? DeviceClass { get; set; }
    public string? Date { get; set; }
    public bool IsNetwork => string.Equals(DeviceClass, "Net", StringComparison.OrdinalIgnoreCase);
    public bool IsGpuOrChipset =>
        string.Equals(DeviceClass, "Display", StringComparison.OrdinalIgnoreCase) ||
        (DeviceClass?.Equals("System", StringComparison.OrdinalIgnoreCase) == true &&
         (Provider ?? "").Contains("AMD", StringComparison.OrdinalIgnoreCase) | (Provider ?? "").Contains("Intel", StringComparison.OrdinalIgnoreCase));
}

public sealed class UserFolderEntry
{
    /// <summary>Desktop, Documents, Pictures, Videos, Music, Downloads.</summary>
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public long SizeBytes { get; set; }
    public long FileCount { get; set; }
    public bool OnOsDrive { get; set; }
    public bool InOneDrive { get; set; }
    public bool Include { get; set; }
    /// <summary>Copy / Skip (not on OS drive) / Skip (OneDrive) / Opt-in.</summary>
    public string Action { get; set; } = "";
}

public sealed class ConfigSuggestion
{
    public string Id { get; set; } = "";
    /// <summary>Installed app this folder belongs to, if matched.</summary>
    public string? AppName { get; set; }
    /// <summary>Path as found.</summary>
    public string Path { get; set; } = "";
    /// <summary>Path with %LOCALAPPDATA% etc. tokens, portable across reinstalls.</summary>
    public string TokenPath { get; set; } = "";
    /// <summary>AppData, LocalAppData, UserProfileDot, MyGames, SavedGames.</summary>
    public string Root { get; set; } = "";
    public bool IsFile { get; set; }
    public long SizeBytes { get; set; }
    public long ExcludedBytes { get; set; }
    public long FileCount { get; set; }
    public DateTime? LastModifiedUtc { get; set; }
    public string MatchReason { get; set; } = "";
    public double Score { get; set; }
    public bool Include { get; set; }
    public List<string> Excludes { get; set; } = new();
    /// <summary>A shipped/user recipe already covers this app, so the generic suggestion is redundant.</summary>
    public string? CoveredByRecipe { get; set; }
}

public sealed class Finding
{
    public Severity Severity { get; set; }
    public string Area { get; set; } = "";
    public string Message { get; set; } = "";

    public Finding() { }
    public Finding(Severity severity, string area, string message)
    {
        Severity = severity;
        Area = area;
        Message = message;
    }
}

public sealed class MachineInfo
{
    public string Name { get; set; } = "";
    public string User { get; set; } = "";
    public string OsBuild { get; set; } = "";
    public string OsDrive { get; set; } = "C:";
    public bool Elevated { get; set; }
}

public sealed class DriveSummary
{
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public string? Format { get; set; }
    public string? Label { get; set; }
    public long TotalBytes { get; set; }
    public long FreeBytes { get; set; }
    public bool IsOsDrive { get; set; }
}

/// <summary>Everything one scan found. Mutable so the review screen can edit Include/Pin/Tier in place.</summary>
public sealed class ScanResult
{
    public DateTime CapturedAtUtc { get; set; } = DateTime.UtcNow;
    public MachineInfo Machine { get; set; } = new();
    public List<AppEntry> Apps { get; set; } = new();
    public List<LibraryEntry> Libraries { get; set; } = new();
    public List<DriverEntry> Drivers { get; set; } = new();
    public List<UserFolderEntry> UserFolders { get; set; } = new();
    public List<ConfigSuggestion> ConfigSuggestions { get; set; } = new();
    public List<DriveSummary> Drives { get; set; } = new();
    public List<Finding> Findings { get; set; } = new();
    /// <summary>Biggest files and folders on the OS drive (cleanup view).</summary>
    public List<BigItem> BigItems { get; set; } = new();
    public string? WingetVersion { get; set; }
    public List<string> ScanLog { get; set; } = new();
}
