namespace Rekit.Engine.Tools;

/// <summary>winget command lines and the exit codes Rekit cares about.</summary>
public static class Winget
{
    public const int PackageAlreadyInstalled = unchecked((int)0x8A150061);
    public const int UpdateNotApplicable = unchecked((int)0x8A15002B);
    public const int NoApplicationsFound = unchecked((int)0x8A150014);
    public const int RebootRequiredToFinish = unchecked((int)0x8A150109);
    public const int RebootRequiredForInstall = unchecked((int)0x8A15010A);
    public const int InstallerRebootInitiated = 1641;
    public const int InstallerRebootRequired = 3010;

    public static List<string> InstallArgs(string id, string source, string? version)
    {
        var a = new List<string> { "install", "--id", id, "--exact", "--silent", "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity", "--source", source };
        if (!string.IsNullOrWhiteSpace(version)) { a.Add("--version"); a.Add(version!); }
        return a;
    }

    public static List<string> ListArgs(string id, string source) =>
        ["list", "--id", id, "--exact", "--source", source, "--accept-source-agreements", "--disable-interactivity"];

    public static bool IsAlreadyInstalled(int code) => code is PackageAlreadyInstalled or UpdateNotApplicable;
    public static bool IsReboot(int code) => code is RebootRequiredToFinish or RebootRequiredForInstall or InstallerRebootInitiated or InstallerRebootRequired;

    /// <summary>winget list prints a table when the package is installed and "No installed package found" otherwise.</summary>
    public static bool ListShowsInstalled(int exitCode, string stdout, string id) =>
        exitCode == 0 && stdout.Contains(id, StringComparison.OrdinalIgnoreCase);

    public static string ExplainExit(int code) => code switch
    {
        0 => "installed",
        PackageAlreadyInstalled => "already installed",
        UpdateNotApplicable => "already installed (no newer version)",
        NoApplicationsFound => "winget couldn't find this package id any more",
        RebootRequiredToFinish or RebootRequiredForInstall => "installed; Windows needs a restart to finish",
        InstallerRebootInitiated or InstallerRebootRequired => "installed; the installer asked for a restart",
        _ => $"winget exit 0x{unchecked((uint)code):X8}",
    };
}
