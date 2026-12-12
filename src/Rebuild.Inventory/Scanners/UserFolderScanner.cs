using Rebuild.Core.Abstractions;
using Rebuild.Core.Models;
using Rebuild.Core.Paths;
using Rebuild.Core.Text;

namespace Rebuild.Inventory.Scanners;

/// <summary>Sizes the user folders and decides what M3 will copy (spec revision: user folder copy).</summary>
public sealed class UserFolderScanner
{
    public static readonly string[] Folders = ["Desktop", "Documents", "Pictures", "Videos", "Music", "Downloads"];

    private readonly IFileSystem _fs;
    private readonly ISystemInfo _sys;

    public UserFolderScanner(IFileSystem fs, ISystemInfo sys)
    {
        _fs = fs;
        _sys = sys;
    }

    public List<string> OneDriveRoots() =>
        new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }
            .Select(_sys.GetEnvironmentVariable)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => PathUtil.Normalize(v!))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    public List<UserFolderEntry> Scan(bool measure, bool includeDownloads, List<Finding> findings, CancellationToken ct)
    {
        var oneDrive = OneDriveRoots();
        var list = new List<UserFolderEntry>();
        foreach (var name in Folders)
        {
            var path = _sys.KnownFolder(name);
            if (path is null || !_fs.DirectoryExists(path)) continue;
            var e = new UserFolderEntry
            {
                Name = name,
                Path = PathUtil.Normalize(path),
                OnOsDrive = PathUtil.IsOnDrive(path, _sys.OsDrive),
                InOneDrive = oneDrive.Any(r => PathUtil.IsUnder(path, r)),
            };
            if (measure)
            {
                var st = FsWalker.Measure(_fs, path, ct: ct);
                e.SizeBytes = st.Bytes;
                e.FileCount = st.Files;
                if (st.Truncated) findings.Add(new Finding(Severity.Info, "User folders", $"{name} has more than 500,000 entries; the size shown is a lower bound."));
            }
            if (!e.OnOsDrive) { e.Action = "Skip: not on the OS drive"; e.Include = false; }
            else if (e.InOneDrive) { e.Action = "Skip: backed up by OneDrive"; e.Include = false; }
            else if (name == "Downloads") { e.Action = includeDownloads ? "Copy (opted in)" : "Opt-in (usually mostly junk)"; e.Include = includeDownloads; }
            else { e.Action = "Copy"; e.Include = true; }
            list.Add(e);
        }

        var toCopy = list.Where(l => l.Include).ToList();
        if (toCopy.Count > 0)
            findings.Add(new Finding(Severity.Info, "User folders",
                $"{string.Join(", ", toCopy.Select(t => t.Name))} live on the OS drive ({Format.Bytes(toCopy.Sum(t => t.SizeBytes))}). M3 copies them into the bundle; M4 can move them to another drive permanently so future reinstalls need no copy."));
        if (oneDrive.Count > 0 && list.Any(l => l.InOneDrive))
            findings.Add(new Finding(Severity.Info, "User folders", $"OneDrive backs up {string.Join(", ", list.Where(l => l.InOneDrive).Select(l => l.Name))}. Make sure it has finished syncing before you wipe."));
        return list;
    }
}
