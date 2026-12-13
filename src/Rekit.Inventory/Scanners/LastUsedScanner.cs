using System.Text;
using Rekit.Core.Abstractions;
using Rekit.Core.Models;
using Rekit.Core.Paths;
using Rekit.Core.Text;

namespace Rekit.Inventory.Scanners;

/// <summary>
/// Works out when each app was last opened, from what Windows already records. Read-only.
/// <list type="bullet">
/// <item>UserAssist (HKCU): Windows' own count of programs and shortcuts started from Start, the taskbar and
/// Explorer, with the time of the last start. Value names are ROT13; data is 72 bytes with a FILETIME at 60.</item>
/// <item>Prefetch (C:\Windows\Prefetch\NAME.EXE-HASH.pf): written each time a program starts, any way it starts.
/// Readable only as administrator; Windows keeps the last 1,024 programs.</item>
/// </list>
/// An app with no record in either is "unknown", never "unused".
/// </summary>
public sealed class LastUsedScanner
{
    public const string UserAssistPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist";
    public const string ExplorerSource = "Start menu, taskbar and Explorer history";
    public const string PrefetchSource = "Windows Prefetch";

    /// <summary>Known folder GUIDs UserAssist uses in place of a path's start.</summary>
    private static readonly (string Guid, Func<ISystemInfo, string?> Path)[] KnownFolders =
    [
        ("{6D809377-6AF0-444B-8957-A3773F02200E}", s => s.ProgramFiles),
        ("{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}", s => s.ProgramFilesX86),
        ("{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}", s => s.LocalAppData),
        ("{3EB685DB-65F9-4CF6-A03A-E3EF65729F3D}", s => s.AppData),
        ("{62AB5D82-FDC1-4DC3-A9DD-070D1D495D97}", s => s.ProgramData),
        ("{F38BF404-1D43-42F2-9305-67DE0B28FC23}", s => WindowsDir(s)),
        ("{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}", s => PathUtil.Combine(WindowsDir(s), "System32")),
        ("{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}", s => PathUtil.Combine(WindowsDir(s), "SysWOW64")),
        ("{374DE290-123F-4565-9164-39C4925E467B}", s => s.KnownFolder("Downloads")),
        ("{B4BFCC3A-DB2C-424C-B029-7FE99A87C641}", s => s.KnownFolder("Desktop")),
        ("{FDD39AD0-238F-46AF-ADB4-6C85480369C7}", s => s.KnownFolder("Documents")),
    ];

    private readonly IFileSystem _fs;
    private readonly IRegistryReader _reg;
    private readonly ISystemInfo _sys;

    public LastUsedScanner(IFileSystem fs, IRegistryReader reg, ISystemInfo sys)
    {
        _fs = fs;
        _reg = reg;
        _sys = sys;
    }

    public sealed record Evidence(
        IReadOnlyDictionary<string, DateTime> ExplorerByPath,
        IReadOnlyList<(string Name, DateTime When)> ExplorerShortcuts,
        IReadOnlyDictionary<string, DateTime> ExplorerByAppId,
        IReadOnlyDictionary<string, DateTime> PrefetchByExe,
        bool PrefetchReadable);

    public static string WindowsDir(ISystemInfo s) => s.GetEnvironmentVariable("SystemRoot") ?? s.GetEnvironmentVariable("windir") ?? s.OsDrive + @"\Windows";

    /// <summary>Reads both sources once.</summary>
    public Evidence Read()
    {
        var byPath = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        var shortcuts = new List<(string, DateTime)>();
        var byAppId = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        foreach (var guid in _reg.GetSubKeyNames(RegHive.CurrentUser, RegView.Registry64, UserAssistPath))
        {
            var key = $@"{UserAssistPath}\{guid}\Count";
            foreach (var enc in _reg.GetValueNames(RegHive.CurrentUser, RegView.Registry64, key))
            {
                if (_reg.GetValue(RegHive.CurrentUser, RegView.Registry64, key, enc) is not byte[] data) continue;
                if (LastRun(data) is not { } when) continue;
                var name = Rot13(enc);
                var path = ExpandKnownFolder(name);
                if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                    shortcuts.Add((PathUtil.GetFileName(path)[..^4], when));
                else if (path.Length > 2 && path[1] == ':')
                    Keep(byPath, PathUtil.Normalize(path), when);
                else if (path.Contains('!') || path.Contains('_'))
                    Keep(byAppId, path.Split('!')[0], when);
            }
        }

        var prefetch = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        var dir = PathUtil.Combine(WindowsDir(_sys), "Prefetch");
        var readable = false;
        foreach (var e in _fs.EnumerateEntries(dir))
        {
            readable = true;
            if (e.IsDirectory || !e.Name.EndsWith(".pf", StringComparison.OrdinalIgnoreCase)) continue;
            var dash = e.Name.LastIndexOf('-');
            if (dash <= 0) continue;
            Keep(prefetch, e.Name[..dash], e.LastWriteUtc);
        }
        return new Evidence(byPath, shortcuts, byAppId, prefetch, readable);
    }

    /// <summary>Fills LastUsedUtc and LastUsedSource on each app that has a record.</summary>
    public void Apply(IEnumerable<AppEntry> apps, Evidence ev)
    {
        foreach (var a in apps)
        {
            if (a.Category is AppCategory.Runtime or AppCategory.DriverPackage) continue;
            DateTime? best = null;
            var sources = new SortedSet<string>();
            void Take(DateTime t, string source)
            {
                if (best is null || t > best) best = t;
                sources.Add(source);
            }

            var dirs = ProgramDirs(a).ToList();
            foreach (var (path, t) in ev.ExplorerByPath)
                if (dirs.Any(d => PathUtil.IsUnder(path, d)) && !IsHousekeepingExe(PathUtil.GetFileName(path))) Take(t, ExplorerSource);
            if (a.PackageFamilyName is { } pfn && ev.ExplorerByAppId.TryGetValue(pfn, out var st)) Take(st, ExplorerSource);
            foreach (var (name, t) in ev.ExplorerShortcuts)
                if (NameMatcher.NameSimilarity(name, a.Name) >= 0.85) Take(t, ExplorerSource);
            if (ev.PrefetchByExe.Count > 0)
                foreach (var exe in Exes(dirs))
                    if (ev.PrefetchByExe.TryGetValue(exe, out var pt)) Take(pt, PrefetchSource);

            if (best is null) continue;
            a.LastUsedUtc = best;
            a.LastUsedSource = string.Join(" and ", sources);
        }
    }

    /// <summary>The app's own program folders: InstallLocation and the uninstaller's folder, when they are an app's own.</summary>
    public IEnumerable<string> ProgramDirs(AppEntry a)
    {
        foreach (var d in new[] { a.InstallLocation, a.ProgramDirHint })
        {
            if (string.IsNullOrWhiteSpace(d)) continue;
            var n = PathUtil.Normalize(d);
            if (n.Length <= 3 || n.Count(c => c == '\\') < 1) continue;
            if (IsSharedRoot(n)) continue;
            yield return n;
        }
    }

    private bool IsSharedRoot(string dir)
    {
        var shared = new[]
        {
            _sys.ProgramFiles, _sys.ProgramFilesX86, _sys.ProgramData, _sys.AppData, _sys.LocalAppData, _sys.UserProfile,
            PathUtil.Combine(_sys.ProgramFiles, "Common Files"), PathUtil.Combine(_sys.ProgramFilesX86, "Common Files"),
            PathUtil.Combine(_sys.LocalAppData, "Programs"), WindowsDir(_sys),
        };
        return shared.Any(s => string.Equals(PathUtil.Normalize(s), dir, StringComparison.OrdinalIgnoreCase))
               || PathUtil.IsUnder(dir, WindowsDir(_sys));
    }

    /// <summary>Program file names (upper case, as Prefetch writes them) in the app's folders, two levels deep.</summary>
    public HashSet<string> Exes(IEnumerable<string> dirs)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in dirs)
        {
            var n = 0;
            foreach (var f in FsWalker.Files(_fs, d, 2))
            {
                if (++n > 2000) break;
                if (!f.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || IsHousekeepingExe(f.Name)) continue;
                set.Add(f.Name.ToUpperInvariant());
            }
        }
        return set;
    }

    /// <summary>Uninstallers, setup and updaters run without anyone using the app.</summary>
    public static bool IsHousekeepingExe(string name)
    {
        var n = name.ToLowerInvariant();
        return n.StartsWith("unins") || n.StartsWith("uninst") || n.StartsWith("setup") || n.StartsWith("update")
               || n.Contains("crash") || n.Contains("updater") || n.StartsWith("install") || n.Contains("elevate")
               || n.StartsWith("maintenanceservice") || n.StartsWith("helper") || n == "notification_helper.exe";
    }

    /// <summary>"Not opened in 90 days" leaves an app out, unless it's on the keep list (Steam, Bitwarden, priority.json).</summary>
    public static int MarkUnused(IEnumerable<AppEntry> apps, DateTime nowUtc, int days, IReadOnlyCollection<string> keepIds, bool untick)
    {
        var cutoff = nowUtc.AddDays(-days);
        var n = 0;
        foreach (var a in apps)
        {
            a.Unused = a.LastUsedUtc is { } t && t < cutoff && a.Category is AppCategory.App or AppCategory.StoreApp;
            if (!a.Unused || !untick || !a.Include || IsKept(a, keepIds)) continue;
            a.Include = false;
            a.ExcludedReason = $"Not opened since {Format.Date(a.LastUsedUtc)} ({a.LastUsedSource})";
            n++;
        }
        return n;
    }

    public static bool IsKept(AppEntry a, IReadOnlyCollection<string> keepIds) =>
        (a.WingetId is { } id && keepIds.Contains(id, StringComparer.OrdinalIgnoreCase))
        || keepIds.Any(k => NameMatcher.NameSimilarity(a.Name, k.Contains('.') ? k[(k.IndexOf('.') + 1)..] : k) >= 0.9)
        || a.Name.Contains("Steam", StringComparison.OrdinalIgnoreCase) && (a.Publisher ?? "").Contains("Valve", StringComparison.OrdinalIgnoreCase)
        || a.Name.Contains("Bitwarden", StringComparison.OrdinalIgnoreCase);

    /// <summary>FILETIME at offset 60 of a Windows 7+ UserAssist record; null when never run.</summary>
    public static DateTime? LastRun(byte[] data)
    {
        if (data.Length < 68) return null;
        var ft = BitConverter.ToInt64(data, 60);
        if (ft <= 0) return null;
        try
        {
            var t = DateTime.FromFileTimeUtc(ft);
            return t.Year < 2000 ? null : t;
        }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    public static byte[] Record(DateTime lastRunUtc, int count = 1)
    {
        var b = new byte[72];
        BitConverter.GetBytes(count).CopyTo(b, 4);
        BitConverter.GetBytes(lastRunUtc.ToFileTimeUtc()).CopyTo(b, 60);
        return b;
    }

    public static string Rot13(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
            sb.Append(c switch
            {
                >= 'a' and <= 'z' => (char)('a' + (c - 'a' + 13) % 26),
                >= 'A' and <= 'Z' => (char)('A' + (c - 'A' + 13) % 26),
                _ => c,
            });
        return sb.ToString();
    }

    public string ExpandKnownFolder(string path)
    {
        foreach (var (g, f) in KnownFolders)
            if (path.StartsWith(g, StringComparison.OrdinalIgnoreCase) && f(_sys) is { } root)
                return PathUtil.Combine(root, path[g.Length..]);
        return path;
    }

    private static void Keep(Dictionary<string, DateTime> d, string k, DateTime t)
    {
        if (!d.TryGetValue(k, out var old) || t > old) d[k] = t;
    }
}
