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

    public static readonly string[] SelfUpdateArgs =
        ["upgrade", "--id", "Microsoft.AppInstaller", "--exact", "--source", "winget", "--silent", "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity"];

    public static bool IsAlreadyInstalled(int code) => code is PackageAlreadyInstalled or UpdateNotApplicable or unchecked((int)0x8A15010D) or unchecked((int)0x8A15010E);
    public static bool IsReboot(int code) => code is RebootRequiredToFinish or RebootRequiredForInstall or InstallerRebootInitiated or InstallerRebootRequired or unchecked((int)0x8A15010B);

    /// <summary>winget list prints a table when the package is installed and "No installed package found" otherwise.</summary>
    public static bool ListShowsInstalled(int exitCode, string stdout, string id) =>
        exitCode == 0 && stdout.Contains(id, StringComparison.OrdinalIgnoreCase);

    public static string ExplainExit(int code) => code switch
    {
        0 => "installed",
        PackageAlreadyInstalled => "already installed",
        UpdateNotApplicable => "already installed (no newer version)",
        NoApplicationsFound => "winget couldn't find this package id any more",
        unchecked((int)0x8A150006) => "the app's own installer reported an error; try installing it by hand",
        unchecked((int)0x8A150008) => "the download failed; check the internet connection and press Retry failed",
        unchecked((int)0x8A150011) => "the installer didn't match winget's checksum (the vendor changed the file); try again later or install by hand",
        unchecked((int)0x8A15005E) => "this winget is too old for the Microsoft Store; update \"App Installer\" in the Store, then press Retry failed",
        unchecked((int)0x8A150101) or unchecked((int)0x8A150103) => "the app or one of its files is in use; close it and press Retry failed",
        unchecked((int)0x8A150102) => "another install was running; press Retry failed",
        unchecked((int)0x8A150104) => "the installer needs something that isn't installed yet; press Retry failed at the end",
        unchecked((int)0x8A150105) => "the disk is full",
        unchecked((int)0x8A150107) => "the installer had no network; press Retry failed",
        unchecked((int)0x8A15010B) => "installed; the installer is restarting Windows",
        unchecked((int)0x8A15010D) => "already installed",
        unchecked((int)0x8A15010E) => "a newer version is already installed",
        unchecked((int)0x8A15010F) => "a policy on this PC blocks this install",
        RebootRequiredToFinish or RebootRequiredForInstall => "installed; Windows needs a restart to finish",
        InstallerRebootInitiated or InstallerRebootRequired => "installed; the installer asked for a restart",
        _ => $"winget exit 0x{unchecked((uint)code):X8}",
    };
}
