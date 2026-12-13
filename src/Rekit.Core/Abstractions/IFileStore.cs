namespace Rekit.Core.Abstractions;

/// <summary>
/// File access that can write. Capture writes only into the bundle through this; restore writes into
/// the new install and always backs a file up first (see <see cref="Backup"/>).
/// </summary>
public interface IFileStore : IFileSystem
{
    void CreateDirectory(string path);
    void WriteAllBytes(string path, byte[] data);
    void WriteAllText(string path, string text);
    void CopyFile(string source, string dest, bool overwrite);
    void MoveFile(string source, string dest);
    void DeleteFile(string path);
    /// <summary>Creates (or replaces) a file and returns a stream to write it; makes the parent folder.</summary>
    Stream Create(string path);
    /// <summary>Lower-case hex SHA-256 of a file.</summary>
    string Sha256(string path);
}

public static class FileStoreExtensions
{
    /// <summary>
    /// Copies <paramref name="path"/> to path.rekit-bak (or .rekit-bak.2, .3 ... if that exists) and returns the
    /// backup path. Null if there was nothing to back up. Spec §12: restore never overwrites without a backup.
    /// </summary>
    public static string? Backup(this IFileStore fs, string path)
    {
        if (!fs.FileExists(path)) return null;
        var bak = path + ".rekit-bak";
        for (var i = 2; fs.FileExists(bak); i++) bak = path + ".rekit-bak." + i;
        fs.CopyFile(path, bak, overwrite: false);
        return bak;
    }

    public static void EnsureParent(this IFileStore fs, string path)
    {
        var parent = Paths.PathUtil.GetParent(path);
        if (parent is not null && !fs.DirectoryExists(parent)) fs.CreateDirectory(parent);
    }
}
