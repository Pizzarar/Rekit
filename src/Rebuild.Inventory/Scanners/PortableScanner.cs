using Rebuild.Core.Abstractions;
using Rebuild.Core.Models;
using Rebuild.Core.Paths;
using Rebuild.Core.Text;

namespace Rebuild.Inventory.Scanners;

/// <summary>
/// Turns folders the user picked (D:\Tools, the MO2/GAMMA folder…) into Tier E copy jobs. A picked folder with
/// an .exe at its top is one app; otherwise each subfolder holding an .exe (two levels deep) is one app.
/// </summary>
public sealed class PortableScanner
{
    private readonly IFileSystem _fs;
    private readonly ISystemInfo _sys;

    public PortableScanner(IFileSystem fs, ISystemInfo sys)
    {
        _fs = fs;
        _sys = sys;
    }

    public List<AppEntry> Scan(IEnumerable<string> folders, List<Finding> findings, CancellationToken ct)
    {
        var apps = new List<AppEntry>();
        foreach (var raw in folders)
        {
            var folder = PathUtil.Normalize(raw);
            if (!_fs.DirectoryExists(folder))
            {
                findings.Add(new Finding(Severity.Warning, "Portable apps", $"`{folder}` doesn't exist."));
                continue;
            }
            var targets = HasExe(folder)
                ? new List<string> { folder }
                : _fs.EnumerateEntries(folder).Where(e => e.IsDirectory && !e.IsReparsePoint && (HasExe(e.FullPath) || SubHasExe(e.FullPath))).Select(e => e.FullPath).ToList();
            if (targets.Count == 0)
            {
                findings.Add(new Finding(Severity.Warning, "Portable apps", $"No programs found in `{folder}`; it was added as one folder."));
                targets.Add(folder);
            }
            foreach (var t in targets)
            {
                var st = FsWalker.Measure(_fs, t, ct: ct);
                var onOs = PathUtil.IsOnDrive(t, _sys.OsDrive);
                var name = PathUtil.GetFileName(t);
                var app = new AppEntry
                {
                    Key = "portable-" + NameMatcher.Slug(name),
                    Name = name,
                    InstallLocation = t,
                    Category = AppCategory.Portable,
                    Tier = Tier.E,
                    SizeBytes = st.Bytes,
                    OnOsDrive = onOs,
                    // Only folders on the OS drive need copying; others survive the reinstall where they are.
                    Include = onOs,
                    Match = MatchConfidence.None,
                };
                app.FoundIn.Add("portable");
                if (!onOs) app.Notes.Add("Not on the OS drive, so it survives the reinstall; tick to copy anyway");
                apps.Add(app);
            }
        }
        return apps;
    }

    private bool HasExe(string dir) =>
        _fs.EnumerateEntries(dir).Any(e => !e.IsDirectory && e.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));

    private bool SubHasExe(string dir) =>
        _fs.EnumerateEntries(dir).Where(e => e.IsDirectory && !e.IsReparsePoint).Take(50).Any(e => HasExe(e.FullPath));
}
