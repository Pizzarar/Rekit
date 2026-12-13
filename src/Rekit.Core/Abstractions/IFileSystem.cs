namespace Rekit.Core.Abstractions;

public readonly record struct FsEntry(
    string FullPath,
    string Name,
    bool IsDirectory,
    bool IsReparsePoint,
    long Length,
    DateTime LastWriteUtc);

/// <summary>Read-only file system access. Capture never writes through this.</summary>
public interface IFileSystem
{
    bool DirectoryExists(string path);
    bool FileExists(string path);
    /// <summary>Immediate children. Never throws on access denied: unreadable folders yield nothing.</summary>
    IEnumerable<FsEntry> EnumerateEntries(string path);
    FsEntry? GetEntry(string path);
    string ReadAllText(string path);
    byte[] ReadAllBytes(string path);
    /// <summary>Opens a file to read as a stream (large files: the encrypted Firefox backup).</summary>
    Stream OpenRead(string path);
}
