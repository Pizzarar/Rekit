using Rekit.Core.Abstractions;

namespace Rekit.Inventory.Windows;

/// <summary>Real file system, read-only. Access-denied and vanished folders yield nothing instead of throwing.</summary>
public sealed class WindowsFileSystem : IFileSystem
{
    private static readonly EnumerationOptions Opts = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false,
    };

    public bool DirectoryExists(string path) => Directory.Exists(path);
    public bool FileExists(string path) => File.Exists(path);

    public IEnumerable<FsEntry> EnumerateEntries(string path)
    {
        IEnumerable<FileSystemInfo> items;
        try
        {
            items = new DirectoryInfo(path).EnumerateFileSystemInfos("*", Opts);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            yield break;
        }
        using var e = items.GetEnumerator();
        while (true)
        {
            FsEntry entry;
            try
            {
                if (!e.MoveNext()) yield break;
                entry = ToEntry(e.Current);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                yield break;
            }
            yield return entry;
        }
    }

    public FsEntry? GetEntry(string path)
    {
        try
        {
            if (Directory.Exists(path)) return ToEntry(new DirectoryInfo(path));
            if (File.Exists(path)) return ToEntry(new FileInfo(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return null;
    }

    public string ReadAllText(string path)
    {
        // FileShare.ReadWrite so files held open by a running launcher (Steam's vdf) can still be read.
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var rd = new StreamReader(fs, detectEncodingFromByteOrderMarks: true);
        return rd.ReadToEnd();
    }

    public Stream OpenRead(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20);

    public byte[] ReadAllBytes(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        return ms.ToArray();
    }

    private static FsEntry ToEntry(FileSystemInfo i) => new(
        i.FullName,
        i.Name,
        (i.Attributes & FileAttributes.Directory) != 0,
        (i.Attributes & FileAttributes.ReparsePoint) != 0,
        i is FileInfo f ? f.Length : 0,
        i.LastWriteTimeUtc);
}
