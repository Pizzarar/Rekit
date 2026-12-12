using System.IO;
using Rebuild.Core.Abstractions;
using Rebuild.Core.Paths;
using Rebuild.Inventory;
using Rebuild.Inventory.Windows;

namespace Rebuild.App;

/// <summary>Wires the real Windows implementations into the inventory service.</summary>
public static class ScanSetup
{
    public static InventoryService CreateService(out ISystemInfo sys)
    {
        var reg = new WindowsRegistryReader();
        sys = new WindowsSystemInfo(reg);
        return new InventoryService(new WindowsFileSystem(), reg, new ProcessRunner(), sys);
    }

    /// <summary>First fixed non-OS drive, else first removable one: X:\RebuildBundle. Null if there is none.</summary>
    public static string? DefaultOutDir(ISystemInfo sys)
    {
        var drives = sys.GetDrives().Where(d => !d.IsOsDrive).ToList();
        var pick = drives.FirstOrDefault(d => d.Type == "Fixed") ?? drives.FirstOrDefault(d => d.Type == "Removable");
        return pick is null ? null : PathUtil.Combine(pick.Name.TrimEnd('\\'), "RebuildBundle");
    }

    /// <summary>Scratch folder for winget's export; the real copy goes into the bundle on save.</summary>
    public static string NewWorkDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "Rebuild", DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(d);
        return d;
    }

    public static ScanOptions Options(string outDir, string workDir) => new()
    {
        WorkDir = workDir,
        SavedMatchesFile = Path.Combine(outDir, "matches.json"),
        RecipeFolders = [Path.Combine(outDir, "recipes")],
    };

    public static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { /* temp; ignore */ }
    }
}
