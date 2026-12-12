using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using Rebuild.Core.Abstractions;
using Rebuild.Core.Models;
using Rebuild.Core.Paths;

namespace Rebuild.Inventory.Windows;

[SupportedOSPlatform("windows")]
public sealed partial class WindowsSystemInfo : ISystemInfo
{
    private readonly IRegistryReader _reg;

    public WindowsSystemInfo(IRegistryReader reg) => _reg = reg;

    private static readonly Dictionary<string, Guid> KnownFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Desktop"] = new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641"),
        ["Documents"] = new("FDD39AD0-238F-46AF-ADB4-6C85480369C7"),
        ["Pictures"] = new("33E28130-4E1E-4676-835A-98395C3BC3BB"),
        ["Videos"] = new("18989B1D-99B5-455B-841C-AB7C74E4DDFC"),
        ["Music"] = new("4BD8D571-6D19-48D3-BE97-422220080E43"),
        ["Downloads"] = new("374DE290-123F-4565-9164-39C4925E467B"),
        ["SavedGames"] = new("4C5C32FF-BB9D-43B0-B5B4-2D72E54EAAA4"),
    };

    [LibraryImport("shell32.dll")]
    private static partial int SHGetKnownFolderPath(in Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

    public string? KnownFolder(string name)
    {
        if (!KnownFolders.TryGetValue(name, out var id)) return null;
        // KF_FLAG_DONT_VERIFY (0x4000): just resolve the path, never create the folder (capture is read-only).
        var hr = SHGetKnownFolderPath(id, 0x4000, IntPtr.Zero, out var p);
        try
        {
            return hr == 0 ? Marshal.PtrToStringUni(p) : null;
        }
        finally
        {
            Marshal.FreeCoTaskMem(p);
        }
    }

    public string OsDrive => (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\');
    public string UserProfile => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public string ProgramData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    public string ProgramFiles => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    public string ProgramFilesX86 => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

    public string? GetEnvironmentVariable(string name) => Environment.GetEnvironmentVariable(name);

    public MachineInfo GetMachine()
    {
        const string cv = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        var build = _reg.GetValue(RegHive.LocalMachine, RegView.Registry64, cv, "CurrentBuild")?.ToString() ?? Environment.OSVersion.Version.Build.ToString();
        var ubr = _reg.GetValue(RegHive.LocalMachine, RegView.Registry64, cv, "UBR")?.ToString();
        var disp = _reg.GetValue(RegHive.LocalMachine, RegView.Registry64, cv, "DisplayVersion")?.ToString();
        bool elevated;
        try
        {
            using var id = WindowsIdentity.GetCurrent();
            elevated = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { elevated = false; }
        return new MachineInfo
        {
            Name = Environment.MachineName,
            User = Environment.UserName,
            OsBuild = build + (ubr is null ? "" : "." + ubr) + (disp is null ? "" : $" ({disp})"),
            OsDrive = OsDrive,
            Elevated = elevated,
        };
    }

    public IReadOnlyList<DriveSummary> GetDrives()
    {
        var list = new List<DriveSummary>();
        foreach (var d in DriveInfo.GetDrives())
        {
            if (d.DriveType is not (DriveType.Fixed or DriveType.Removable)) continue;
            try
            {
                if (!d.IsReady) continue;
                list.Add(new DriveSummary
                {
                    Name = d.Name.TrimEnd('\\'),
                    Type = d.DriveType.ToString(),
                    Format = d.DriveFormat,
                    Label = d.VolumeLabel,
                    TotalBytes = d.TotalSize,
                    FreeBytes = d.AvailableFreeSpace,
                    IsOsDrive = PathUtil.IsOnDrive(d.Name, OsDrive),
                });
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return list;
    }
}
