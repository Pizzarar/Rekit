using Rekit.Core.Paths;

namespace Rekit.Engine.Bundle;

/// <summary>Where things live inside a bundle folder (spec §9).</summary>
public sealed class BundleLayout
{
    public BundleLayout(string root) => Root = PathUtil.Normalize(root);

    public string Root { get; }
    public string Manifest => Path("manifest.json");
    public string Exe => Path("Rekit.exe");
    /// <summary>Console front for command lines (waits, prints, returns the exit code).</summary>
    public string Com => Path("Rekit.com");
    public string State => Path("state.json");
    public string Checklist => Path("checklist.md");
    public string ChecklistHtml => Path("checklist.html");
    public string Autounattend => Path("autounattend.xml");
    public string Drivers => Path("drivers");
    public string Hashes => Path("hashes.json");
    public string Logs => Path("logs");
    public string RestoreDir => Path("restore");
    public string ChangeLog => Path(@"restore\changes.json");
    public string RestoreReportHtml => Path(@"restore\report.html");
    public string RestoreReportMd => Path(@"restore\report.md");
    public string PlanMd => Path(@"restore\plan.md");
    public string RestoreLog => Path(@"logs\restore.log");
    public string SettingsFile => Path(@"settings\settings.json");
    public string NvidiaFile => Path(@"nvidia\profiles.json");
    public string NvidiaNip => Path(@"nvidia\customized.nip");
    public string NvidiaFullBackup => Path(@"nvidia\full-database.nvdrs");
    public string FirefoxBackup => Path(@"secure\firefox-profile.rekitsec");
    public string Priority => Path("priority.json");
    public string NvidiaBeforeRestore => Path(@"restore\nvidia-before.nvdrs");

    public string Installers(string id) => Path(@"installers\" + Safe(id));
    public string Portable(string id) => Path(@"portable\" + Safe(id));
    public string Config(string recipeId) => Path(@"configs\" + Safe(recipeId));
    public string UserData(string name) => Path(@"userdata\" + Safe(name));
    public string ManualInstallers => Path(@"installers\_manual");

    public string Path(string relative) => PathUtil.Combine(Root, relative);

    public string Relative(string full)
    {
        var f = PathUtil.Normalize(full);
        return PathUtil.IsUnder(f, Root) && f.Length > Root.Length ? f[(Root.TrimEnd('\\').Length + 1)..] : f;
    }

    /// <summary>A folder-safe version of an id ("Valve.Steam" stays, "a/b:c" becomes "a_b_c").</summary>
    public static string Safe(string id)
    {
        var bad = new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };
        var s = new string(id.Select(c => bad.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        return s.Length == 0 ? "_" : s;
    }
}
