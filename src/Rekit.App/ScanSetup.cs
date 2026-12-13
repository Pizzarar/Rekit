using System.IO;
using Rekit.Core.Abstractions;
using Rekit.Core.Paths;
using Rekit.Inventory;
using Rekit.Inventory.Windows;

namespace Rekit.App;

/// <summary>Wires the real Windows implementations into the inventory service.</summary>
public static class ScanSetup
{
    public static InventoryService CreateService(out ISystemInfo sys)
    {
        var reg = new WindowsRegistryReader();
        sys = new WindowsSystemInfo(reg);
        return new InventoryService(new WindowsFileSystem(), reg, new ProcessRunner(), sys);
    }

    /// <summary>First fixed non-OS drive, else first removable one: X:\RekitBundle. Null if there is none.</summary>
    public static string? DefaultOutDir(ISystemInfo sys)
    {
        var drives = sys.GetDrives().Where(d => !d.IsOsDrive).ToList();
        var pick = drives.FirstOrDefault(d => d.Type == "Fixed") ?? drives.FirstOrDefault(d => d.Type == "Removable");
        return pick is null ? null : PathUtil.Combine(pick.Name.TrimEnd('\\'), "RekitBundle");
    }

    /// <summary>Scratch folder for winget's export; the real copy goes into the bundle on save.</summary>
    public static string NewWorkDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "Rekit", DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(d);
        return d;
    }

    public static ScanOptions Options(string outDir, string workDir)
    {
        var o = new ScanOptions
        {
            WorkDir = workDir,
            SavedMatchesFile = Path.Combine(outDir, "matches.json"),
            RecipeFolders = [Path.Combine(outDir, "recipes")],
        };
        // Apps on the bundle's install-first list are never left out for being unused.
        var priority = Path.Combine(outDir, "priority.json");
        try
        {
            if (File.Exists(priority))
                o.KeepAppIds.AddRange(Rekit.Engine.Priority.PriorityList.Parse(File.ReadAllText(priority)).Select(p => p.Id));
        }
        catch { /* unreadable priority.json: the defaults still apply */ }
        return o;
    }

    public static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { /* temp; ignore */ }
    }
}
