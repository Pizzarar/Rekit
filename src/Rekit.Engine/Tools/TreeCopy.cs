namespace Rekit.Engine.Tools;

/// <summary>File-by-file copy through IFileStore, for small trees (app configs). Big trees use robocopy.</summary>
public static class TreeCopy
{
    public static bool Excluded(string name, IReadOnlyList<string> globs) => globs.Any(g => PathUtil.GlobMatch(name, g));

    /// <summary>Every file under <paramref name="root"/> as (full path, path relative to root). Skips junctions and excluded names.</summary>
    public static IEnumerable<(string Full, string Rel)> Files(IFileSystem fs, string root, IReadOnlyList<string> exclude)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        var rootN = PathUtil.Normalize(root);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            foreach (var e in fs.EnumerateEntries(dir).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (e.IsReparsePoint || Excluded(e.Name, exclude)) continue;
                if (e.IsDirectory) stack.Push(e.FullPath);
                else yield return (e.FullPath, PathUtil.Normalize(e.FullPath)[(rootN.Length + 1)..]);
            }
        }
    }

    /// <summary>Folder-safe name for a token: %APPDATA% becomes APPDATA.</summary>
    public static string TokenDir(string tokenPath) => tokenPath.Replace("%", "");
}
