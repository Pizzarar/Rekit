using System.Security.Cryptography;
using Rekit.Inventory.Windows;

namespace Rekit.Engine.Windows;

/// <summary>Real file system with writes. Only the bundle builder and restore steps get one of these.</summary>
public sealed class WindowsFileStore : IFileStore
{
    private readonly WindowsFileSystem _read = new();

    public bool DirectoryExists(string path) => _read.DirectoryExists(path);
    public bool FileExists(string path) => _read.FileExists(path);
    public IEnumerable<FsEntry> EnumerateEntries(string path) => _read.EnumerateEntries(path);
    public FsEntry? GetEntry(string path) => _read.GetEntry(path);
    public string ReadAllText(string path) => _read.ReadAllText(path);
    public byte[] ReadAllBytes(string path) => _read.ReadAllBytes(path);
    public Stream OpenRead(string path) => _read.OpenRead(path);

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);
    public void WriteAllBytes(string path, byte[] data) { this.EnsureParent(path); File.WriteAllBytes(path, data); }

    public void WriteAllText(string path, string text)
    {
        this.EnsureParent(path);
        // Write then swap, so a crash mid-write never leaves a half state.json.
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }

    public void CopyFile(string source, string dest, bool overwrite) { this.EnsureParent(dest); File.Copy(source, dest, overwrite); }
    public void MoveFile(string source, string dest) { this.EnsureParent(dest); File.Move(source, dest); }
    public void DeleteFile(string path) => File.Delete(path);

    public Stream Create(string path)
    {
        this.EnsureParent(path);
        return new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
    }

    public string Sha256(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        return Convert.ToHexStringLower(SHA256.HashData(fs));
    }
}
