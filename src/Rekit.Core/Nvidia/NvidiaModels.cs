namespace Rekit.Core.Nvidia;

/// <summary>
/// NVIDIA driver settings (the DRS database behind "Manage 3D settings" in NVIDIA Control Panel) that the
/// user changed: global settings live in the Base Profile, per-game settings in program profiles.
/// </summary>
public sealed class NvidiaCapture
{
    public int Schema { get; set; } = 1;
    public string? DriverVersion { get; set; }
    public DateTime CapturedAt { get; set; }
    public List<NvProfile> Profiles { get; set; } = new();
    /// <summary>Settings Rekit saw but can't carry (binary values).</summary>
    public int SkippedBinary { get; set; }
    public List<string> Notes { get; set; } = new();
}

public sealed class NvProfile
{
    public string Name { get; set; } = "";
    /// <summary>The Base Profile holds the global settings ("Global Settings" tab in NVIDIA Control Panel).</summary>
    public bool IsBase { get; set; }
    /// <summary>False for profiles the user created (Rekit recreates those, with their programs).</summary>
    public bool IsPredefined { get; set; } = true;
    /// <summary>Programs the user added to this profile.</summary>
    public List<NvApp> Apps { get; set; } = new();
    public List<NvSetting> Settings { get; set; } = new();
}

public sealed class NvApp
{
    public string AppName { get; set; } = "";
    public string? FriendlyName { get; set; }
    public string? Launcher { get; set; }
}

public enum NvSettingType
{
    Dword = 0,
    Binary = 1,
    String = 2,
    WString = 3,
}

public sealed class NvSetting
{
    public uint Id { get; set; }
    public string? Name { get; set; }
    public NvSettingType Type { get; set; }
    public uint? DwordValue { get; set; }
    public string? StringValue { get; set; }
}

public sealed record NvApplyResult(int Applied, int Unchanged, int ProfilesCreated, List<string> Problems);

/// <summary>NVIDIA driver settings through NvAPI's DRS functions. Only the Windows build talks to the driver.</summary>
public interface INvidiaDrs
{
    /// <summary>The NVIDIA driver (nvapi64.dll) is installed and answers.</summary>
    bool IsAvailable { get; }
    string? DriverVersion { get; }
    /// <summary>Every setting the user changed from the driver's default, in every profile.</summary>
    NvidiaCapture ExportCustomized();
    /// <summary>Writes the captured settings into the current driver's database and saves it (needs admin).</summary>
    NvApplyResult Apply(NvidiaCapture capture);
    /// <summary>Whole database to a file (NvAPI_DRS_SaveSettingsToFile). Kept as a backup, not restored across driver versions.</summary>
    void SaveDatabase(string file);
    /// <summary>Loads a database file and saves it as the live one (used by Revert).</summary>
    void LoadDatabase(string file);
}

/// <summary>Used where there's no NVIDIA driver (or not Windows). Every call reports "not available".</summary>
public sealed class NoNvidia : INvidiaDrs
{
    public bool IsAvailable => false;
    public string? DriverVersion => null;
    public NvidiaCapture ExportCustomized() => new();
    public NvApplyResult Apply(NvidiaCapture capture) => new(0, 0, 0, ["The NVIDIA driver isn't installed."]);
    public void SaveDatabase(string file) => throw new InvalidOperationException("The NVIDIA driver isn't installed.");
    public void LoadDatabase(string file) => throw new InvalidOperationException("The NVIDIA driver isn't installed.");
}
