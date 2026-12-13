using Rekit.Core.Paths;

namespace Rekit.Engine.Browsers;

/// <summary>
/// Finds and registers Firefox profiles through %APPDATA%\Mozilla\Firefox\profiles.ini (and installs.ini).
/// Firefox 67+ keeps a default per install in [Install...] sections; older ones use Default=1 on a [Profile] section.
/// </summary>
public static class FirefoxProfiles
{
    public const string RestoredName = "rekit-restored";
    /// <summary>Relative path of the restored profile, as profiles.ini writes it.</summary>
    public const string RestoredRelPath = "Profiles/rekit.restored";

    public static string Root(ISystemInfo sys) => PathUtil.Combine(sys.AppData, @"Mozilla\Firefox");
    public static string ProfilesIni(ISystemInfo sys) => PathUtil.Combine(Root(sys), "profiles.ini");
    public static string InstallsIni(ISystemInfo sys) => PathUtil.Combine(Root(sys), "installs.ini");
    public static string RestoredDir(ISystemInfo sys) => PathUtil.Combine(Root(sys), RestoredRelPath.Replace('/', '\\'));

    public sealed record Profile(string Name, string Dir, bool IsDefault);

    public static string Resolve(ISystemInfo sys, string path, bool relative) =>
        relative ? PathUtil.Combine(Root(sys), path.Replace('/', '\\')) : PathUtil.Normalize(path.Replace('/', '\\'));

    public static List<Profile> List(IFileSystem fs, ISystemInfo sys)
    {
        var file = ProfilesIni(sys);
        if (!fs.FileExists(file)) return [];
        var ini = IniFile.Parse(fs.ReadAllText(file));
        var installDefaults = ini.Sections.Where(s => s.Name.StartsWith("Install", StringComparison.OrdinalIgnoreCase))
            .Select(s => s.Get("Default")).Where(d => !string.IsNullOrWhiteSpace(d))
            .Select(d => Resolve(sys, d!, !IsAbsolute(d!)))
            .ToList();
        var list = new List<Profile>();
        foreach (var s in ini.Sections.Where(s => s.Name.StartsWith("Profile", StringComparison.OrdinalIgnoreCase)))
        {
            var path = s.Get("Path");
            if (string.IsNullOrWhiteSpace(path)) continue;
            var dir = Resolve(sys, path, s.Get("IsRelative") != "0");
            var isDefault = installDefaults.Any(d => d.Equals(dir, StringComparison.OrdinalIgnoreCase)) || (installDefaults.Count == 0 && s.Get("Default") == "1");
            list.Add(new Profile(s.Get("Name") ?? PathUtil.GetFileName(dir), dir, isDefault));
        }
        return list;
    }

    /// <summary>The profile Firefox opens by default and that exists on disk, else the only one there is.</summary>
    public static Profile? Default(IFileSystem fs, ISystemInfo sys)
    {
        var all = List(fs, sys).Where(p => fs.DirectoryExists(p.Dir)).ToList();
        return all.FirstOrDefault(p => p.IsDefault) ?? (all.Count == 1 ? all[0] : all.OrderByDescending(p => p.Name.Contains("default-release", StringComparison.OrdinalIgnoreCase)).FirstOrDefault());
    }

    private static bool IsAbsolute(string p) => p.Length > 2 && p[1] == ':';

    /// <summary>
    /// Adds the restored profile to profiles.ini and makes it the default: Default=1 on its [Profile] section, and the
    /// Default of every [Install...] section points at it (so a Firefox that already ran switches too). A Firefox that
    /// has never run claims the Default=1 profile on its first start, since the profile's compatibility.ini names the
    /// same install folder.
    /// </summary>
    public static string Register(string? profilesIni)
    {
        var ini = profilesIni is null ? new IniFile() : IniFile.Parse(profilesIni);
        var general = ini.GetOrAdd("General");
        general.Set("StartWithLastProfile", "1");
        if (general.Get("Version") is null) general.Set("Version", "2");

        IniFile.Section? mine = null;
        var profiles = ini.Sections.Where(s => s.Name.StartsWith("Profile", StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var p in profiles)
        {
            if (string.Equals(p.Get("Path")?.Replace('\\', '/'), RestoredRelPath, StringComparison.OrdinalIgnoreCase)) mine = p;
            else p.Remove("Default");
        }
        if (mine is null)
        {
            var n = 0;
            while (ini.Find("Profile" + n) is not null) n++;
            mine = new IniFile.Section("Profile" + n);
            // Keep [Profile] sections before [Install] ones, as Firefox writes them.
            var at = ini.Sections.FindIndex(s => s.Name.StartsWith("Install", StringComparison.OrdinalIgnoreCase));
            if (at < 0) ini.Sections.Add(mine); else ini.Sections.Insert(at, mine);
        }
        mine.Set("Name", RestoredName);
        mine.Set("IsRelative", "1");
        mine.Set("Path", RestoredRelPath);
        mine.Set("Default", "1");

        foreach (var inst in ini.Sections.Where(s => s.Name.StartsWith("Install", StringComparison.OrdinalIgnoreCase)))
        {
            inst.Set("Default", RestoredRelPath);
            inst.Set("Locked", "1");
        }
        return ini.ToString();
    }

    /// <summary>installs.ini mirrors the [Install...] sections without the prefix; point each at the restored profile.</summary>
    public static string? RegisterInstalls(string? installsIni)
    {
        if (installsIni is null) return null;
        var ini = IniFile.Parse(installsIni);
        if (ini.Sections.Count == 0) return null;
        foreach (var s in ini.Sections)
        {
            s.Set("Default", RestoredRelPath);
            s.Set("Locked", "1");
        }
        return ini.ToString();
    }

    public static bool IsRegistered(string? profilesIni) =>
        profilesIni is not null && IniFile.Parse(profilesIni).Sections
            .Any(s => string.Equals(s.Get("Path")?.Replace('\\', '/'), RestoredRelPath, StringComparison.OrdinalIgnoreCase));
}
