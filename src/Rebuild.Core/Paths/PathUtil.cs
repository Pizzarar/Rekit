namespace Rebuild.Core.Paths;

/// <summary>Windows path helpers that behave the same on Linux (for tests).</summary>
public static class PathUtil
{
    public static string Normalize(string path)
    {
        var p = path.Replace('/', '\\').Trim().Trim('"');
        while (p.Length > 3 && p.EndsWith('\\')) p = p[..^1];
        return p;
    }

    public static string Combine(string a, string b)
    {
        if (string.IsNullOrEmpty(a)) return b;
        if (string.IsNullOrEmpty(b)) return a;
        return a.TrimEnd('\\', '/') + "\\" + b.TrimStart('\\', '/');
    }

    /// <summary>"C:" from "c:\foo". Null for UNC or relative paths.</summary>
    public static string? DriveOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var p = Normalize(path);
        if (p.Length >= 2 && char.IsLetter(p[0]) && p[1] == ':') return char.ToUpperInvariant(p[0]) + ":";
        return null;
    }

    public static bool IsOnDrive(string? path, string drive) =>
        string.Equals(DriveOf(path), DriveOf(drive) ?? drive, StringComparison.OrdinalIgnoreCase);

    public static string GetFileName(string path)
    {
        var p = Normalize(path);
        var i = p.LastIndexOf('\\');
        return i >= 0 ? p[(i + 1)..] : p;
    }

    public static string? GetParent(string path)
    {
        var p = Normalize(path);
        var i = p.LastIndexOf('\\');
        if (i <= 0 || i == p.Length - 1) return null; // relative name, or a drive root like C:\
        if (i == 2 && p[1] == ':') return p[..3];
        return p[..i];
    }

    /// <summary>True if <paramref name="path"/> is <paramref name="root"/> or below it.</summary>
    public static bool IsUnder(string path, string root)
    {
        var p = Normalize(path);
        var r = Normalize(root);
        if (p.Equals(r, StringComparison.OrdinalIgnoreCase)) return true;
        return p.StartsWith(r.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Simple * and ? glob, case-insensitive.</summary>
    public static bool GlobMatch(string text, string pattern)
    {
        return GlobMatch(text.AsSpan(), pattern.AsSpan());
    }

    private static bool GlobMatch(ReadOnlySpan<char> t, ReadOnlySpan<char> p)
    {
        int ti = 0, pi = 0, star = -1, mark = 0;
        while (ti < t.Length)
        {
            if (pi < p.Length && (p[pi] == '?' || char.ToLowerInvariant(p[pi]) == char.ToLowerInvariant(t[ti])))
            {
                ti++; pi++;
            }
            else if (pi < p.Length && p[pi] == '*')
            {
                star = pi++;
                mark = ti;
            }
            else if (star >= 0)
            {
                pi = star + 1;
                ti = ++mark;
            }
            else return false;
        }
        while (pi < p.Length && p[pi] == '*') pi++;
        return pi == p.Length;
    }
}
