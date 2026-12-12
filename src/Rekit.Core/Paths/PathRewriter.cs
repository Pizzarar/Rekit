namespace Rekit.Core.Paths;

/// <summary>
/// Rewrites old-install paths inside config text (spec §6 pathRewrite): C:\Users\old -> C:\Users\new, also in the
/// JSON-escaped (C:\\Users\\old) and forward-slash (C:/Users/old) spellings apps use.
/// </summary>
public sealed class PathRewriter
{
    private readonly List<(string From, string To)> _pairs = new();

    public PathRewriter(IReadOnlyDictionary<string, string> oldPaths, PathTokens newMap)
    {
        foreach (var (token, oldValue) in oldPaths.OrderByDescending(kv => kv.Value.Length))
        {
            var newValue = newMap.Expand(token);
            if (newValue.Equals(token, StringComparison.OrdinalIgnoreCase)) continue; // token unknown on this PC
            var o = PathUtil.Normalize(oldValue);
            var n = PathUtil.Normalize(newValue);
            if (o.Length < 3 || o.Equals(n, StringComparison.OrdinalIgnoreCase)) continue;
            _pairs.Add((o, n));
        }
    }

    public bool IsNoOp => _pairs.Count == 0;

    public string Rewrite(string text)
    {
        foreach (var (from, to) in _pairs)
        {
            text = Replace(text, from, to);
            text = Replace(text, from.Replace("\\", "\\\\"), to.Replace("\\", "\\\\"));
            text = Replace(text, from.Replace('\\', '/'), to.Replace('\\', '/'));
        }
        return text;
    }

    /// <summary>Replaces <paramref name="from"/> only where it is a whole path prefix (not followed by a letter or digit).</summary>
    private static string Replace(string text, string from, string to)
    {
        var idx = text.IndexOf(from, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return text;
        var sb = new System.Text.StringBuilder(text.Length);
        var pos = 0;
        while (idx >= 0)
        {
            var end = idx + from.Length;
            var boundary = end >= text.Length || !char.IsLetterOrDigit(text[end]);
            sb.Append(text, pos, idx - pos);
            sb.Append(boundary ? to : text.Substring(idx, from.Length));
            pos = end;
            idx = text.IndexOf(from, pos, StringComparison.OrdinalIgnoreCase);
        }
        sb.Append(text, pos, text.Length - pos);
        return sb.ToString();
    }

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".json", ".jsonc", ".ini", ".cfg", ".conf", ".config", ".xml", ".txt", ".yaml", ".yml", ".toml", ".vdf",
        ".properties", ".ps1", ".reg", ".gitconfig", ".plist", ".lua", ".settings", ".code-workspace",
    };

    /// <summary>Files Rekit is willing to rewrite. Binary formats are copied untouched.</summary>
    public static bool IsTextFile(string path, byte[] data)
    {
        var name = PathUtil.GetFileName(path);
        var dot = name.LastIndexOf('.');
        var ext = dot >= 0 ? name[dot..] : "";
        if (ext.Length > 0 && !TextExtensions.Contains(ext)) return false;
        if (data.Length > 8 * 1024 * 1024) return false;
        // No extension (.gitconfig style dotfiles count as an extension above): text only if there are no NUL bytes.
        return !data.AsSpan(0, Math.Min(data.Length, 8192)).Contains((byte)0);
    }
}
