using Rekit.Core.Abstractions;

namespace Rekit.Core.Settings;

/// <summary>One registry value Rekit carries over. Capture records the value you had; restore puts it back.</summary>
public sealed record SettingValueDef(RegHive Hive, string Path, string Name, RegKind Kind);

public sealed record SettingDef(string Id, string Title, string Group, bool NeedsReboot, bool NeedsSignOut, params SettingValueDef[] Values);

/// <summary>
/// Windows settings with a documented registry home that Windows reads back without fuss (spec §8, widened).
/// Anything protected (default apps, Widgets toggle) or stored as an opaque blob (night light, Start pins)
/// is left to the checklist instead.
/// </summary>
public static class SettingsCatalog
{
    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string Mouse = @"Control Panel\Mouse";
    private const string Keyboard = @"Control Panel\Keyboard";

    private static SettingValueDef Cu(string path, string name, RegKind kind = RegKind.DWord) => new(RegHive.CurrentUser, path, name, kind);
    private static SettingValueDef Lm(string path, string name, RegKind kind = RegKind.DWord) => new(RegHive.LocalMachine, path, name, kind);

    public static readonly IReadOnlyList<SettingDef> All =
    [
        new("darkMode", "Dark mode (apps and Windows)", "Appearance", false, false,
            Cu(Personalize, "AppsUseLightTheme"), Cu(Personalize, "SystemUsesLightTheme")),
        new("transparency", "Transparency effects", "Appearance", false, false, Cu(Personalize, "EnableTransparency")),
        new("accentOnTaskbar", "Accent colour on Start and taskbar", "Appearance", false, false, Cu(Personalize, "ColorPrevalence")),

        new("fileExtensions", "Show file name extensions", "File Explorer", false, true, Cu(Advanced, "HideFileExt")),
        new("hiddenFiles", "Show hidden files", "File Explorer", false, true, Cu(Advanced, "Hidden")),
        new("explorerOpensTo", "File Explorer opens to (Home / This PC)", "File Explorer", false, true, Cu(Advanced, "LaunchTo")),
        new("compactView", "Compact view in File Explorer", "File Explorer", false, true, Cu(Advanced, "UseCompactMode")),

        new("taskbarAlignment", "Taskbar alignment (left / centre)", "Taskbar and Start", false, true, Cu(Advanced, "TaskbarAl")),
        new("taskViewButton", "Task view button", "Taskbar and Start", false, true, Cu(Advanced, "ShowTaskViewButton")),
        new("searchBox", "Search on the taskbar (hidden / icon / box)", "Taskbar and Start", false, true,
            Cu(@"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode")),
        new("clockSeconds", "Seconds in the taskbar clock", "Taskbar and Start", false, true, Cu(Advanced, "ShowSecondsInSystemClock")),
        new("endTask", "\"End task\" on taskbar right-click", "Taskbar and Start", false, true,
            Cu(Advanced + @"\TaskbarDeveloperSettings", "TaskbarEndTask")),
        new("startLayout", "Start layout (more pins / more recommendations)", "Taskbar and Start", false, true, Cu(Advanced, "Start_Layout")),
        new("startRecentFiles", "Recent files in Start and Jump Lists", "Taskbar and Start", false, true, Cu(Advanced, "Start_TrackDocs")),

        new("mouseAccel", "Mouse acceleration (Enhance pointer precision)", "Mouse and keyboard", false, true,
            Cu(Mouse, "MouseSpeed", RegKind.String), Cu(Mouse, "MouseThreshold1", RegKind.String), Cu(Mouse, "MouseThreshold2", RegKind.String)),
        new("mouseSpeed", "Pointer speed", "Mouse and keyboard", false, true, Cu(Mouse, "MouseSensitivity", RegKind.String)),
        new("keyRepeat", "Keyboard repeat delay and rate", "Mouse and keyboard", false, true,
            Cu(Keyboard, "KeyboardDelay", RegKind.String), Cu(Keyboard, "KeyboardSpeed", RegKind.String)),
        new("numLock", "Num Lock at sign-in", "Mouse and keyboard", false, true, Cu(Keyboard, "InitialKeyboardIndicators", RegKind.String)),
        new("stickyKeys", "Sticky / Toggle / Filter keys shortcuts", "Mouse and keyboard", false, true,
            Cu(@"Control Panel\Accessibility\StickyKeys", "Flags", RegKind.String),
            Cu(@"Control Panel\Accessibility\ToggleKeys", "Flags", RegKind.String),
            Cu(@"Control Panel\Accessibility\Keyboard Response", "Flags", RegKind.String)),
        new("clipboardHistory", "Clipboard history", "Mouse and keyboard", false, false, Cu(@"Software\Microsoft\Clipboard", "EnableClipboardHistory")),

        new("gameMode", "Game Mode", "Gaming", false, false, Cu(@"Software\Microsoft\GameBar", "AutoGameModeEnabled")),
        new("gameBar", "Game Bar opens with the controller button", "Gaming", false, false, Cu(@"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled")),
        new("gameDvr", "Background recording (Game DVR)", "Gaming", false, true,
            Cu(@"System\GameConfigStore", "GameDVR_Enabled"),
            Cu(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled")),
        new("hags", "Hardware-accelerated GPU scheduling", "Gaming", true, false,
            Lm(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode")),

        new("fastStartup", "Fast Startup", "Power", true, false,
            Lm(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled")),
    ];

    public static SettingDef? Find(string id) => All.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Things people set up again by hand. Windows protects them or keeps them in opaque blobs.</summary>
    public static readonly IReadOnlyList<string> ChecklistOnly =
    [
        "Default apps (browser, PDF, media): Settings > Apps > Default apps. Windows 11 protects these from scripts.",
        "HDR, refresh rate and resolution for each monitor: Settings > System > Display (also see the NVIDIA list).",
        "Display scaling and multi-monitor arrangement: Settings > System > Display.",
        "Night light schedule: Settings > System > Display > Night light.",
        "Start menu pins and taskbar pins: pin them again; Windows keeps them in a format that doesn't carry over.",
        "Widgets on the taskbar: Settings > Personalization > Taskbar (Windows blocks scripts from changing it).",
        "Wallpaper and lock screen picture: Settings > Personalization.",
        "Default sound output and input devices: Settings > System > Sound.",
        "Windows Hello PIN, fingerprint or face sign-in.",
    ];
}

/// <summary>A captured registry value. Value is null when it didn't exist on the old PC.</summary>
public sealed class CapturedValue
{
    public string Hive { get; set; } = "";
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public RegKind Kind { get; set; }
    /// <summary>DWORD as a decimal string, strings as-is.</summary>
    public string? Value { get; set; }
}

public sealed class CapturedSetting
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public bool NeedsReboot { get; set; }
    public bool NeedsSignOut { get; set; }
    public List<CapturedValue> Values { get; set; } = new();
}

public sealed class PowerCapture
{
    public string? ActiveGuid { get; set; }
    public string? ActiveName { get; set; }
    public bool BuiltIn { get; set; }
    /// <summary>Bundle-relative .pow file for a custom plan.</summary>
    public string? ExportFile { get; set; }
}

public sealed class SettingsCapture
{
    public int Schema { get; set; } = 1;
    public List<CapturedSetting> Settings { get; set; } = new();
    public PowerCapture? Power { get; set; }
}

public static class RegValues
{
    public static string? ToText(object? v) => v switch
    {
        null => null,
        int i => unchecked((uint)i).ToString(),
        uint u => u.ToString(),
        long l => l.ToString(),
        string s => s,
        string[] a => string.Join("\n", a),
        byte[] b => Convert.ToBase64String(b),
        _ => v.ToString(),
    };

    public static object FromText(string text, RegKind kind) => kind switch
    {
        RegKind.DWord => unchecked((int)uint.Parse(text)),
        RegKind.QWord => long.Parse(text),
        RegKind.MultiString => text.Split('\n'),
        RegKind.Binary => Convert.FromBase64String(text),
        _ => text,
    };

    public static RegHive ParseHive(string s) => s.Equals("HKLM", StringComparison.OrdinalIgnoreCase) || s.Equals(nameof(RegHive.LocalMachine), StringComparison.OrdinalIgnoreCase)
        ? RegHive.LocalMachine : RegHive.CurrentUser;

    public static string HiveName(RegHive h) => h == RegHive.LocalMachine ? "HKLM" : "HKCU";
}
