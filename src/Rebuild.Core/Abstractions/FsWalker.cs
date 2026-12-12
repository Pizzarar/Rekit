using Rebuild.Core.Paths;

namespace Rebuild.Core.Abstractions;

public sealed record DirStats(long Bytes, long Files, DateTime? LastWriteUtc, long ExcludedBytes, IReadOnlyList<string> ExcludedDirs, bool Truncated);

public static class FsWalker
{
    /// <summary>
    /// Size, file count and newest write time of a folder. Never follows junctions/symlinks (the
    /// "My Music" style legacy junctions in Documents loop back on themselves). Folders matched by
    /// <paramref name="isExcluded"/> are measured separately and reported, not counted.
    /// </summary>
    public static DirStats Measure(IFileSystem fs, string root, Func<string, bool>? isExcluded = null, int maxEntries = 500_000, CancellationToken ct = default)
    {
        long bytes = 0, files = 0, excluded = 0;
        DateTime? newest = null;
        var excludedDirs = new List<string>();
        var visited = 0;
        var truncated = false;
        var stack = new Stack<(string Path, bool Excluded)>();
        stack.Push((root, false));
        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var (dir, inExcluded) = stack.Pop();
            foreach (var e in fs.EnumerateEntries(dir))
            {
                if (++visited > maxEntries) { truncated = true; stack.Clear(); break; }
                if (e.IsReparsePoint) continue;
                if (e.IsDirectory)
                {
                    var ex = inExcluded;
                    if (!ex && isExcluded is not null && isExcluded(e.Name))
                    {
                        ex = true;
                        excludedDirs.Add(e.FullPath);
                    }
                    stack.Push((e.FullPath, ex));
                }
                else
                {
                    if (inExcluded || (isExcluded is not null && isExcluded(e.Name)))
                    {
                        excluded += e.Length;
                        continue;
                    }
                    bytes += e.Length;
                    files++;
                    if (newest is null || e.LastWriteUtc > newest) newest = e.LastWriteUtc;
                }
            }
        }
        return new DirStats(bytes, files, newest, excluded, excludedDirs, truncated);
    }

    /// <summary>Files under root (no reparse points), breadth first, limited depth.</summary>
    public static IEnumerable<FsEntry> Files(IFileSystem fs, string root, int maxDepth)
    {
        var q = new Queue<(string, int)>();
        q.Enqueue((root, 0));
        while (q.Count > 0)
        {
            var (dir, depth) = q.Dequeue();
            foreach (var e in fs.EnumerateEntries(dir))
            {
                if (e.IsReparsePoint) continue;
                if (e.IsDirectory) { if (depth < maxDepth) q.Enqueue((e.FullPath, depth + 1)); }
                else yield return e;
            }
        }
    }

    public static string Join(string a, string b) => PathUtil.Combine(a, b);
}
