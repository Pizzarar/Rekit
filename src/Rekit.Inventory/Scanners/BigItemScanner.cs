using Rekit.Core.Abstractions;
using Rekit.Core.Models;
using Rekit.Core.Paths;
using Rekit.Core.Text;

namespace Rekit.Inventory.Scanners;

public sealed class BigItemOptions
{
    public long MinFileBytes { get; set; } = 500L * 1024 * 1024;
    public long MinFolderBytes { get; set; } = 1024L * 1024 * 1024;
    public int MaxFiles { get; set; } = 40;
    public int MaxFolders { get; set; } = 40;
    /// <summary>Stops walking after this many entries, so a huge drive can't stall the scan.</summary>
    public int MaxEntries { get; set; } = 2_000_000;
}

/// <summary>A folder or file the bundle copies: a ticked user folder, config folder or recipe path.</summary>
public sealed record CopyRoot(string Path, string Label);

/// <summary>
/// Finds the biggest files and folders on the OS drive, the only drive a reset wipes. Read-only: it never deletes
/// anything. Each item says whether the bundle would copy it, so big junk can be kept out of the bundle.
/// </summary>
public sealed class BigItemScanner
{
    /// <summary>Folders at the top of C:\ that belong to Windows or to installed programs, not to the user.</summary>
    public static readonly HashSet<string> SystemRootFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows", "Program Files", "Program Files (x86)", "ProgramData", "Users", "Recovery", "PerfLogs",
        "System Volume Information", "Config.Msi", "OneDriveTemp", "MSOCache", "Documents and Settings", "Intel", "AMD", "NVIDIA",
        "inetpub", "Windows.old", "$Recycle.Bin", "$WinREAgent", "$Windows.~BT", "$Windows.~WS", "$SysReset", "ESD", "Boot",
    };

    /// <summary>AppData and ProgramData folders that Windows itself makes; never called leftovers.</summary>
    private static readonly HashSet<string> WindowsOwned = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft", "Packages", "Temp", "Comms", "ConnectedDevicesPlatform", "D3DSCache", "CrashDumps", "Programs",
        "Publishers", "PlaceholderTileLogoFolder", "VirtualStore", "IsolatedStorage", "Package Cache", "USOPrivate", "USOShared",
        "ssh", "SoftwareDistribution", "Windows", "WindowsHolographicDevices", "Application Data", "History",
        "Temporary Internet Files", "Microsoft_Corporation", "SquirrelTemp", "regid.1991-06.com.microsoft", "Desktop", "Documents",
        "Start Menu", "Templates", "Downloaded Installations", "DiagnosticsHub", "MicrosoftEdge", "Mozilla", "Google",
        "NuGet", "npm", "npm-cache", "pip", "Docker", "Intel", "NVIDIA", "NVIDIA Corporation", "AMD", "Realtek",
    };

    private static readonly HashSet<string> CacheNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Temp", "tmp", "cache", "Cache", "caches", "CrashDumps", "D3DSCache", "npm-cache", "pip", "GPUCache", "ShaderCache",
        "DXCache", "NVIDIA", "Downloaded Installations", "Package Cache", "SquirrelTemp", ".cache", "NuGet",
    };

    public static readonly string[] UserFolderNames = ["Desktop", "Documents", "Downloads", "Pictures", "Videos", "Music", "Saved Games", "OneDrive"];

    private readonly IFileSystem _fs;
    private readonly ISystemInfo _sys;

    public BigItemScanner(IFileSystem fs, ISystemInfo sys)
    {
        _fs = fs;
        _sys = sys;
    }

    private sealed class Group
    {
        public long Bytes;
        public long Files;
        public DateTime? Newest;
    }

    public List<BigItem> Scan(ScanResult scan, IReadOnlyList<CopyRoot> copyRoots, IReadOnlyList<string> portableFolders,
        BigItemOptions opt, List<Finding> findings, CancellationToken ct = default)
    {
        var os = _sys.OsDrive;
        var groups = new Dictionary<string, Group>(StringComparer.OrdinalIgnoreCase);
        var files = new PriorityQueue<FsEntry, long>();
        var budget = opt.MaxEntries;
        var truncated = false;

        void Walk(string root, Func<string, int> groupDepth)
        {
            if (!_fs.DirectoryExists(root) || !PathUtil.IsOnDrive(root, os)) return;
            var rootN = PathUtil.Normalize(root);
            var stack = new Stack<(string Dir, int Depth, string? Group, string? First)>();
            stack.Push((rootN, 0, groupDepth("") == 0 ? rootN : null, null));
            while (stack.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var (dir, depth, group, first) = stack.Pop();
                foreach (var e in _fs.EnumerateEntries(dir))
                {
                    if (--budget < 0) { truncated = true; return; }
                    if (e.IsReparsePoint) continue;
                    if (e.IsDirectory)
                    {
                        var f = first ?? e.Name;
                        var g = group ?? (groupDepth(f) == depth + 1 ? PathUtil.Normalize(e.FullPath) : null);
                        stack.Push((e.FullPath, depth + 1, g, f));
                        continue;
                    }
                    if (group is not null)
                    {
                        if (!groups.TryGetValue(group, out var gs)) groups[group] = gs = new Group();
                        gs.Bytes += e.Length;
                        gs.Files++;
                        if (gs.Newest is null || e.LastWriteUtc > gs.Newest) gs.Newest = e.LastWriteUtc;
                    }
                    if (e.Length >= opt.MinFileBytes)
                    {
                        files.Enqueue(e, e.Length);
                        if (files.Count > opt.MaxFiles) files.Dequeue();
                    }
                }
            }
        }

        // The user profile: AppData\Local\<app>, Documents\<folder>, and one level for everything else.
        Walk(_sys.UserProfile, first =>
            first.Equals("AppData", StringComparison.OrdinalIgnoreCase) ? 3
            : UserFolderNames.Contains(first, StringComparer.OrdinalIgnoreCase) ? 2
            : first.Length == 0 ? -1 : 1);
        Walk(_sys.ProgramData, first => first.Length == 0 ? -1 : 1);
        // Folders of your own at the top of C:\ (C:\Games, C:\Tools ...), each as one item.
        foreach (var e in _fs.EnumerateEntries(os + "\\"))
        {
            if (!e.IsDirectory || e.IsReparsePoint || e.Name.StartsWith('$') || SystemRootFolders.Contains(e.Name)) continue;
            Walk(e.FullPath, _ => 0);
        }
        // An earlier Windows left behind by an upgrade.
        Walk(os + @"\Windows.old", _ => 0);

        if (truncated)
            findings.Add(new Finding(Severity.Info, "Cleanup", $"Stopped sizing {os} after {opt.MaxEntries:N0} files; the biggest items shown may be missing some."));

        var items = new List<BigItem>();
        foreach (var (path, g) in groups.Where(kv => kv.Value.Bytes >= opt.MinFolderBytes).OrderByDescending(kv => kv.Value.Bytes).Take(opt.MaxFolders))
            items.Add(new BigItem { Path = path, IsFolder = true, SizeBytes = g.Bytes, FileCount = g.Files, LastWriteUtc = g.Newest });
        var fileList = new List<FsEntry>();
        while (files.Count > 0) fileList.Add(files.Dequeue());
        foreach (var f in fileList.OrderByDescending(f => f.Length))
            items.Add(new BigItem { Path = PathUtil.Normalize(f.FullPath), SizeBytes = f.Length, FileCount = 1, LastWriteUtc = f.LastWriteUtc });

        foreach (var i in items) Describe(i, scan, copyRoots, portableFolders);
        return items.OrderByDescending(i => i.SizeBytes).ToList();
    }

    /// <summary>Recipe paths plus the ticked config folders.</summary>
    public static List<CopyRoot> Roots(IEnumerable<CopyRoot> recipeRoots, IEnumerable<ConfigSuggestion> suggestions) =>
        recipeRoots.Concat(suggestions.Where(c => c.Include).Select(c => new CopyRoot(c.Path, $"{c.AppName ?? "suggested"} settings"))).ToList();

    /// <summary>Area, what the bundle does with it, a hint, and the leftover flag.</summary>
    public void Describe(BigItem i, ScanResult scan, IReadOnlyList<CopyRoot> copyRoots, IReadOnlyList<string> portableFolders)
    {
        i.Area = Area(i.Path);
        var name = PathUtil.GetFileName(i.Path);
        var parent = PathUtil.GetParent(i.Path) ?? "";
        i.Hint = Hint(i, name);

        var userFolder = scan.UserFolders.FirstOrDefault(u => PathUtil.IsUnder(i.Path, u.Path));
        var root = copyRoots.FirstOrDefault(r => PathUtil.IsUnder(i.Path, r.Path));
        var inside = copyRoots.FirstOrDefault(r => PathUtil.IsUnder(r.Path, i.Path) && !PathUtil.IsUnder(i.Path, r.Path));
        if (portableFolders.Any(p => PathUtil.IsUnder(i.Path, p) || PathUtil.IsUnder(p, i.Path)))
            i.WhatHappens = "Copied as a portable app (untick it on the Apps tab)";
        else if (userFolder is { Include: true } || root is not null)
        {
            i.CopiedByRekit = true;
            i.Include = i.Hint is null || i.Hint.StartsWith("Archive", StringComparison.Ordinal) || i.Hint.StartsWith("Virtual", StringComparison.Ordinal);
            i.WhatHappens = userFolder is { Include: true } ? $"Copied with {userFolder.Name}" : $"Copied as {root!.Label}";
        }
        else if (inside is not null)
            i.WhatHappens = $"Partly copied ({inside.Label}); the rest goes with the reset";
        else if (userFolder is not null)
            i.WhatHappens = $"Not copied ({userFolder.Name} is unticked); the reset wipes it";
        else if (i.Area == "Windows.old")
            i.WhatHappens = "Not copied; the reset removes it";
        else
            i.WhatHappens = "Not copied; the reset wipes it";

        // AppData\Local\X, AppData\Roaming\X and ProgramData\X folders no installed app owns.
        var appDataParents = new[] { _sys.LocalAppData, _sys.AppData, _sys.ProgramData, PathUtil.Combine(PathUtil.GetParent(_sys.LocalAppData) ?? "", "LocalLow") };
        if (i.IsFolder && appDataParents.Any(p => string.Equals(PathUtil.Normalize(p), parent, StringComparison.OrdinalIgnoreCase))
            && !WindowsOwned.Contains(name) && !CacheNames.Contains(name) && !OwnedByApp(name, scan.Apps) && !HoldsPrograms(i.Path))
        {
            i.Leftover = true;
            i.Hint ??= "Left over from an app that isn't installed now";
            if (i.CopiedByRekit && i.Hint.StartsWith("Left over", StringComparison.Ordinal)) i.Include = false;
        }
    }

    /// <summary>A folder with .exe files near its top (ProgramData\chocolatey\bin) is a program kept outside the
    /// installed list, not a leftover.</summary>
    private bool HoldsPrograms(string dir, int depth = 0)
    {
        foreach (var e in _fs.EnumerateEntries(dir))
        {
            if (!e.IsDirectory && e.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return true;
            if (e.IsDirectory && !e.IsReparsePoint && depth < 1 && HoldsPrograms(e.FullPath, depth + 1)) return true;
        }
        return false;
    }

    public static bool OwnedByApp(string folder, IEnumerable<AppEntry> apps)
    {
        var f = NameMatcher.Normalize(folder).Replace(" ", "");
        if (f.Length < 2) return true;
        foreach (var a in apps)
        {
            var n = NameMatcher.Normalize(a.Name).Replace(" ", "");
            var p = NameMatcher.Normalize(a.Publisher).Replace(" ", "");
            var id = (a.WingetId ?? "").ToLowerInvariant().Replace(".", "");
            if (n.Length > 0 && (n.Contains(f) || f.Contains(n))) return true;
            // Publisher folders (Mozilla, JetBrains) count; a folder that only starts with a publisher's name
            // (ContosoOldTool vs Contoso) doesn't, or every removed app from a publisher would look owned.
            if (p.Length > 2 && p.Contains(f)) return true;
            if (id.Length > 2 && id.Contains(f)) return true;
            if (a.InstallLocation is { } loc && PathUtil.GetFileName(loc).Replace(" ", "").Equals(folder.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)) return true;
            if (NameMatcher.NameSimilarity(folder, a.Name) >= 0.8) return true;
        }
        return false;
    }

    public string Area(string path)
    {
        var os = _sys.OsDrive;
        if (PathUtil.IsUnder(path, os + @"\Windows.old")) return "Windows.old";
        if (PathUtil.IsUnder(path, _sys.LocalAppData)) return "AppData (Local)";
        if (PathUtil.IsUnder(path, _sys.AppData)) return "AppData (Roaming)";
        var localLow = PathUtil.Combine(PathUtil.GetParent(_sys.LocalAppData) ?? "", "LocalLow");
        if (PathUtil.IsUnder(path, localLow)) return "AppData (LocalLow)";
        if (PathUtil.IsUnder(path, _sys.ProgramData)) return "ProgramData";
        foreach (var n in UserFolderNames)
            if (_sys.KnownFolder(n.Replace(" ", "")) is { } k && PathUtil.IsUnder(path, k)) return n;
        if (PathUtil.IsUnder(path, _sys.UserProfile)) return "Your user folder";
        return $"Other on {os}";
    }

    public static string? Hint(BigItem i, string name)
    {
        if (i.IsFolder)
        {
            if (CacheNames.Contains(name)) return "Cache or temporary files; apps rebuild them";
            if (name.Equals("Windows.old", StringComparison.OrdinalIgnoreCase)) return "An earlier Windows install";
            return null;
        }
        var ext = System.IO.Path.GetExtension(name).ToLowerInvariant();
        return ext switch
        {
            ".iso" => "Disk image; you can download it again",
            // These hold a machine or a backup of one, not a download: never left out unless you say so.
            ".img" or ".vhd" or ".vhdx" or ".vmdk" or ".vdi" or ".qcow2" => "Virtual machine disk or drive image; it may hold data that exists nowhere else",
            ".exe" or ".msi" or ".msix" or ".msixbundle" or ".appx" => "Installer; you can download it again",
            ".dmp" or ".mdmp" or ".hdmp" => "Crash dump",
            ".tmp" or ".temp" or ".log" or ".etl" => "Temporary or log file",
            ".zip" or ".7z" or ".rar" or ".tar" or ".gz" => "Archive; check whether you still need it",
            _ => null,
        };
    }
}
