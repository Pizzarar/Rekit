using System.Text.Json;
using Rekit.Engine.Bundle;
using Rekit.Engine.Tools;

namespace Rekit.Engine.Docs;

/// <summary>
/// hashes.json: SHA-256 of every file Rekit put in the bundle, so "Verify bundle" can prove the drive reads back
/// intact before you wipe. User-folder copies are checked by file count and size instead (hashing hundreds of GB
/// would take hours).
/// </summary>
public sealed class BundleIndex
{
    public DateTime BuiltAt { get; set; }
    public Dictionary<string, string> Files { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Top-level folders and files that change after the build or are checked another way.</summary>
    public static readonly string[] Skip = ["logs", "restore", "userdata", "state.json", "hashes.json", "manifest.json"];

    public static IEnumerable<(string Full, string Rel)> Indexed(IFileStore fs, BundleLayout b) =>
        TreeCopy.Files(fs, b.Root, []).Where(f => !Skip.Contains(f.Rel.Split('\\')[0], StringComparer.OrdinalIgnoreCase));

    public static BundleIndex Build(IFileStore fs, BundleLayout b)
    {
        var idx = new BundleIndex { BuiltAt = DateTime.UtcNow };
        foreach (var (full, rel) in Indexed(fs, b)) idx.Files[rel] = fs.Sha256(full);
        return idx;
    }

    public string Serialize() => JsonSerializer.Serialize(this, Json);
    public static BundleIndex Load(string json) => JsonSerializer.Deserialize<BundleIndex>(json, Json) ?? new();
}

public sealed record VerifyResult(int Checked, List<string> Problems)
{
    public bool Ok => Problems.Count == 0;
}

public static class BundleVerifier
{
    public static VerifyResult Verify(IFileStore fs, BundleLayout b, Rekit.Core.Manifest.RekitManifest m)
    {
        var problems = new List<string>();
        if (!fs.FileExists(b.Manifest)) problems.Add("manifest.json is missing.");
        if (!fs.FileExists(b.Exe)) problems.Add("Rekit.exe is missing from the bundle.");
        var n = 0;
        if (!fs.FileExists(b.Hashes)) problems.Add("hashes.json is missing, so the files can't be checked. Build the bundle again.");
        else
        {
            var idx = BundleIndex.Load(fs.ReadAllText(b.Hashes));
            foreach (var (rel, hash) in idx.Files)
            {
                n++;
                var full = b.Path(rel);
                if (!fs.FileExists(full)) { problems.Add($"Missing: {rel}"); continue; }
                string actual;
                try { actual = fs.Sha256(full); }
                catch (Exception ex) { problems.Add($"Can't read {rel}: {ex.Message}"); continue; }
                if (!actual.Equals(hash, StringComparison.OrdinalIgnoreCase)) problems.Add($"Changed or damaged: {rel}");
            }
        }
        // Files that never made it into the bundle have no hash to miss, so report what the build itself said failed.
        if (m.Bundle is null) problems.Add("Only a scan was saved here, not a full bundle. Build the bundle before you wipe.");
        foreach (var p in (m.Bundle?.Problems ?? []).Where(p => p.Severity == "error" && p.Area != "Bundle"))
            problems.Add($"Incomplete when built: [{p.Area}] {p.Message}");
        // Where the bundle is now, not where it was built: it may have been moved off the OS drive since.
        if (Rekit.Core.Paths.PathUtil.IsOnDrive(b.Root, m.Machine.OsDrive))
            problems.Add($"The bundle is on the Windows drive ({m.Machine.OsDrive}), which the reinstall erases. Move it to another drive.");
        foreach (var u in m.Bundle?.UserData ?? [])
        {
            var dir = b.Path(u.Dir);
            var files = TreeCopy.Files(fs, dir, []).ToList();
            n += files.Count;
            if (files.Count < u.Files) problems.Add($"{u.Name}: {files.Count} of {u.Files} files present in {u.Dir}.");
        }
        return new VerifyResult(n, problems);
    }
}
