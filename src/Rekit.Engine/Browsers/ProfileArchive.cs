using System.Formats.Tar;
using System.IO.Compression;
using Rekit.Core.Paths;

namespace Rekit.Engine.Browsers;

public sealed record ArchiveResult(int Files, long Bytes, List<string> Unreadable);

/// <summary>
/// Packs a browser profile folder into a gzip-compressed tar written straight into a stream (an
/// <see cref="Rekit.Core.Secure.EncryptingStream"/>), and unpacks it again. Nothing passes through a temporary file.
/// </summary>
public static class ProfileArchive
{
    /// <summary>Left out: caches and telemetry Firefox rebuilds, crash dumps, and the lock files of a running Firefox.</summary>
    public static readonly string[] SkipNames =
    [
        "cache2", "startupCache", "thumbnails", "shader-cache", "jumpListCache", "crashes", "minidumps", "datareporting",
        "saved-telemetry-pings", "safebrowsing", "safebrowsing-updating", "parent.lock", ".parentlock", "lock", "*.tmp",
    ];

    public static bool Skip(string name) => SkipNames.Any(g => PathUtil.GlobMatch(name, g));

    public static ArchiveResult Write(IFileSystem fs, string dir, Stream output, CancellationToken ct = default)
    {
        var files = 0;
        long bytes = 0;
        var unreadable = new List<string>();
        using (var gz = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        using (var tar = new TarWriter(gz, TarEntryFormat.Pax, leaveOpen: true))
        {
            void Walk(string current, string rel)
            {
                foreach (var e in fs.EnumerateEntries(current).OrderBy(e => e.Name, StringComparer.Ordinal))
                {
                    ct.ThrowIfCancellationRequested();
                    if (e.IsReparsePoint || Skip(e.Name)) continue;
                    var name = rel.Length == 0 ? e.Name : rel + "/" + e.Name;
                    if (e.IsDirectory)
                    {
                        Walk(e.FullPath, name);
                        continue;
                    }
                    Stream src;
                    try { src = fs.OpenRead(e.FullPath); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        unreadable.Add(name);
                        continue;
                    }
                    using (src)
                    {
                        var entry = new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = src };
                        if (e.LastWriteUtc > DateTime.UnixEpoch) entry.ModificationTime = new DateTimeOffset(DateTime.SpecifyKind(e.LastWriteUtc, DateTimeKind.Utc));
                        tar.WriteEntry(entry);
                    }
                    files++;
                    bytes += e.Length;
                }
            }
            Walk(dir, "");
        }
        return new ArchiveResult(files, bytes, unreadable);
    }

    /// <summary>Unpacks into <paramref name="dest"/>. Refuses names that would land outside it.</summary>
    public static int Extract(IFileStore fs, Stream input, string dest, CancellationToken ct = default)
    {
        var n = 0;
        using var gz = new GZipStream(input, CompressionMode.Decompress, leaveOpen: true);
        using var tar = new TarReader(gz, leaveOpen: true);
        if (!fs.DirectoryExists(dest)) fs.CreateDirectory(dest);
        while (tar.GetNextEntry(copyData: false) is { } entry)
        {
            ct.ThrowIfCancellationRequested();
            var rel = SafeRelative(entry.Name) ?? throw new InvalidDataException("The backup holds an unsafe file name: " + entry.Name);
            var target = PathUtil.Combine(dest, rel);
            if (entry.EntryType == TarEntryType.Directory)
            {
                if (!fs.DirectoryExists(target)) fs.CreateDirectory(target);
                continue;
            }
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile)) continue; // no links
            using var outFile = fs.Create(target);
            entry.DataStream?.CopyTo(outFile);
            n++;
        }
        return n;
    }

    /// <summary>Counts the files without writing anything (read-back check after capture).</summary>
    public static int Count(Stream input, CancellationToken ct = default)
    {
        var n = 0;
        using var gz = new GZipStream(input, CompressionMode.Decompress, leaveOpen: true);
        using var tar = new TarReader(gz, leaveOpen: true);
        while (tar.GetNextEntry(copyData: false) is { } entry)
        {
            ct.ThrowIfCancellationRequested();
            if (entry.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile)
            {
                entry.DataStream?.CopyTo(Stream.Null); // forces every block through the integrity check
                n++;
            }
        }
        return n;
    }

    /// <summary>"a/b.txt" becomes "a\b.txt"; null for rooted paths, drive letters, "..", or empty parts.</summary>
    public static string? SafeRelative(string name)
    {
        var parts = name.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || name.StartsWith('/') || name.StartsWith('\\')) return null;
        foreach (var p in parts)
            if (p is "." or ".." || p.Contains(':') || p.IndexOfAny(['*', '?', '"', '<', '>', '|']) >= 0 || p.Any(char.IsControl)) return null;
        return string.Join('\\', parts);
    }
}
