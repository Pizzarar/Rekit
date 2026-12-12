using System.Text;
using System.Text.Json;
using Rebuild.Core.Abstractions;
using Rebuild.Core.Models;
using Rebuild.Core.Paths;
using Rebuild.Inventory.Parsing;

namespace Rebuild.Inventory.Scanners;

/// <summary>Finds game libraries so restore can re-link instead of re-download (spec §7).</summary>
public sealed class LibraryScanner
{
    private readonly IFileSystem _fs;
    private readonly IRegistryReader _reg;
    private readonly ISystemInfo _sys;

    public LibraryScanner(IFileSystem fs, IRegistryReader reg, ISystemInfo sys)
    {
        _fs = fs;
        _reg = reg;
        _sys = sys;
    }

    public List<LibraryEntry> Scan(IReadOnlyList<UninstallEntry> uninstall, IReadOnlyList<DriveSummary> drives, List<Finding> findings)
    {
        var libs = new List<LibraryEntry>();
        Try(() => libs.AddRange(Steam()), "Steam", findings);
        Try(() => libs.AddRange(Epic()), "Epic", findings);
        Try(() => libs.AddRange(Gog()), "GOG", findings);
        Try(() => libs.AddRange(FromUninstall(uninstall)), "EA/Battle.net/Ubisoft", findings);
        Try(() => libs.AddRange(Xbox(drives)), "Xbox", findings);

        foreach (var l in libs)
        {
            l.OnOsDrive = PathUtil.IsOnDrive(l.Path, _sys.OsDrive);
            if (l.OnOsDrive && l.GameCount > 0)
                findings.Add(new Finding(Severity.Warning, "Game libraries",
                    $"{Title(l.Launcher)} library `{l.Path}` is on the OS drive with {l.GameCount} game(s). A reinstall wipes it; move the games to another drive first if you don't want to re-download them."));
        }
        return libs;
    }

    private static void Try(Action a, string what, List<Finding> findings)
    {
        try { a(); }
        catch (Exception ex) { findings.Add(new Finding(Severity.Info, "Game libraries", $"{what} scan skipped: {ex.Message}")); }
    }

    public static string Title(string launcher) => launcher switch
    {
        "steam" => "Steam",
        "epic" => "Epic",
        "gog" => "GOG",
        "ea" => "EA app",
        "battlenet" => "Battle.net",
        "ubisoft" => "Ubisoft Connect",
        "xbox" => "Xbox app",
        _ => launcher,
    };

    public string? SteamRoot()
    {
        var p = _reg.GetValue(RegHive.CurrentUser, RegView.Registry64, @"Software\Valve\Steam", "SteamPath")?.ToString()
                ?? _reg.GetValue(RegHive.LocalMachine, RegView.Registry32, @"SOFTWARE\Valve\Steam", "InstallPath")?.ToString();
        return string.IsNullOrWhiteSpace(p) ? null : PathUtil.Normalize(p);
    }

    public IEnumerable<LibraryEntry> Steam()
    {
        var root = SteamRoot();
        if (root is null) yield break;
        var vdf = new[] { PathUtil.Combine(root, @"steamapps\libraryfolders.vdf"), PathUtil.Combine(root, @"config\libraryfolders.vdf") }
            .FirstOrDefault(_fs.FileExists);
        var folders = new List<SteamLibraryFolder>();
        if (vdf is not null) folders = SteamFiles.ParseLibraryFolders(_fs.ReadAllText(vdf));
        if (!folders.Any(f => PathUtil.Normalize(f.Path).Equals(root, StringComparison.OrdinalIgnoreCase)))
            folders.Insert(0, new SteamLibraryFolder(root, new Dictionary<string, long>()));

        foreach (var f in folders.DistinctBy(f => PathUtil.Normalize(f.Path).ToLowerInvariant()))
        {
            var path = PathUtil.Normalize(f.Path);
            var steamapps = PathUtil.Combine(path, "steamapps");
            var lib = new LibraryEntry { Launcher = "steam", Path = path, Relink = "Semi-automatic" };
            long size = 0;
            foreach (var e in _fs.EnumerateEntries(steamapps).Where(e => !e.IsDirectory && e.Name.StartsWith("appmanifest_", StringComparison.OrdinalIgnoreCase) && e.Name.EndsWith(".acf", StringComparison.OrdinalIgnoreCase)))
            {
                SteamAppManifest? m = null;
                try { m = SteamFiles.ParseAppManifest(_fs.ReadAllText(e.FullPath)); } catch { /* unreadable manifest */ }
                lib.GameCount++;
                if (m is null) continue;
                if (m.Name.Length > 0) lib.Games.Add(m.Name);
                if (m.InstallDir.Length > 0) lib.GamePaths.Add(PathUtil.Combine(steamapps, "common\\" + m.InstallDir));
                size += m.SizeOnDisk > 0 ? m.SizeOnDisk : f.AppSizes.GetValueOrDefault(m.AppId);
            }
            lib.SizeBytes = size > 0 ? size : f.AppSizes.Values.Sum() is var s and > 0 ? s : null;
            if (lib.GameCount > 0 || _fs.DirectoryExists(steamapps)) yield return lib;
        }
    }

    public IEnumerable<LibraryEntry> Epic()
    {
        var dir = PathUtil.Combine(_sys.ProgramData, @"Epic\EpicGamesLauncher\Data\Manifests");
        if (!_fs.DirectoryExists(dir)) yield break;
        var games = new List<(string Name, string Location, long Size)>();
        foreach (var e in _fs.EnumerateEntries(dir).Where(e => !e.IsDirectory && e.Name.EndsWith(".item", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                using var doc = JsonDocument.Parse(_fs.ReadAllText(e.FullPath));
                var loc = JsonUtil.Str(doc.RootElement, "InstallLocation");
                if (string.IsNullOrWhiteSpace(loc)) continue;
                games.Add((JsonUtil.Str(doc.RootElement, "DisplayName") ?? PathUtil.GetFileName(loc), PathUtil.Normalize(loc), JsonUtil.Long(doc.RootElement, "InstallSize") ?? 0));
            }
            catch (JsonException) { }
        }
        foreach (var g in Group(games, "epic", "Guided, one game at a time")) yield return g;
    }

    public IEnumerable<LibraryEntry> Gog()
    {
        const string key = @"SOFTWARE\GOG.com\Games";
        var games = new List<(string, string, long)>();
        foreach (var id in _reg.GetSubKeyNames(RegHive.LocalMachine, RegView.Registry32, key))
        {
            var path = _reg.GetValue(RegHive.LocalMachine, RegView.Registry32, key + "\\" + id, "path")?.ToString();
            if (string.IsNullOrWhiteSpace(path)) continue;
            var name = _reg.GetValue(RegHive.LocalMachine, RegView.Registry32, key + "\\" + id, "gameName")?.ToString() ?? PathUtil.GetFileName(path);
            games.Add((name, PathUtil.Normalize(path), 0));
        }
        return Group(games, "gog", "Guided (Scan and import folders)");
    }

    /// <summary>EA app, Battle.net and Ubisoft games register normal uninstall entries; their parent folders are the libraries.</summary>
    public IEnumerable<LibraryEntry> FromUninstall(IReadOnlyList<UninstallEntry> uninstall)
    {
        var map = new (string Launcher, string Publisher, string LauncherName)[]
        {
            ("ea", "Electronic Arts", "EA app"),
            ("battlenet", "Blizzard Entertainment", "Battle.net"),
            ("ubisoft", "Ubisoft", "Ubisoft Connect"),
        };
        foreach (var (launcher, publisher, launcherName) in map)
        {
            var games = uninstall
                .Where(u => u.Publisher?.Contains(publisher, StringComparison.OrdinalIgnoreCase) == true &&
                            !string.IsNullOrWhiteSpace(u.InstallLocation) &&
                            !u.DisplayName.Contains(launcherName, StringComparison.OrdinalIgnoreCase) &&
                            !u.DisplayName.Equals("EA app", StringComparison.OrdinalIgnoreCase) &&
                            !u.DisplayName.Contains("Battle.net", StringComparison.OrdinalIgnoreCase))
                .Select(u => (u.DisplayName, PathUtil.Normalize(u.InstallLocation!), (u.EstimatedSizeKb ?? 0) * 1024))
                .DistinctBy(g => g.Item2.ToLowerInvariant())
                .ToList();
            foreach (var g in Group(games, launcher, "Guided (Locate game)")) yield return g;
        }
    }

    /// <summary>The Xbox app marks each drive's game folder with a .GamingRoot file ("RGBX" + UTF-16 folder names).</summary>
    public IEnumerable<LibraryEntry> Xbox(IReadOnlyList<DriveSummary> drives)
    {
        foreach (var d in drives)
        {
            var marker = d.Name.TrimEnd('\\') + "\\.GamingRoot";
            if (!_fs.FileExists(marker)) continue;
            foreach (var folder in ParseGamingRoot(_fs.ReadAllBytes(marker)))
            {
                var path = d.Name.TrimEnd('\\') + "\\" + folder.TrimStart('\\');
                var games = _fs.EnumerateEntries(path).Where(e => e.IsDirectory && !e.IsReparsePoint).Select(e => e.Name).ToList();
                yield return new LibraryEntry { Launcher = "xbox", Path = PathUtil.Normalize(path), GameCount = games.Count, Games = games, GamePaths = games.Select(g => PathUtil.Combine(path, g)).ToList(), Relink = "Checklist only (usually re-downloads)" };
            }
        }
    }

    public static List<string> ParseGamingRoot(byte[] bytes)
    {
        if (bytes.Length < 10 || Encoding.ASCII.GetString(bytes, 0, 4) != "RGBX") return [];
        var text = Encoding.Unicode.GetString(bytes, 8, (bytes.Length - 8) / 2 * 2);
        return text.Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(s => s.Trim().Length > 0).ToList();
    }

    private static IEnumerable<LibraryEntry> Group(IEnumerable<(string Name, string Location, long Size)> games, string launcher, string relink)
    {
        foreach (var g in games.GroupBy(g => (PathUtil.GetParent(g.Location) ?? g.Location).ToLowerInvariant()))
        {
            var first = g.First();
            yield return new LibraryEntry
            {
                Launcher = launcher,
                Path = PathUtil.GetParent(first.Location) ?? first.Location,
                GameCount = g.Count(),
                Games = g.Select(x => x.Name).ToList(),
                GamePaths = g.Select(x => x.Location).ToList(),
                SizeBytes = g.Sum(x => x.Size) is var s and > 0 ? s : null,
                Relink = relink,
            };
        }
    }
}
