using Rekit.Core.Abstractions;

namespace Rekit.Core.Paths;

/// <summary>
/// Turns machine-specific paths into tokenized ones (%LOCALAPPDATA%\Foo) and back, so a capture
/// from the old install restores into the new profile even if the user name or drive letters differ.
/// </summary>
public sealed class PathTokens
{
    private readonly List<(string Token, string Value)> _map;

    public PathTokens(IEnumerable<(string Token, string Value)> map)
    {
        // Longest value first so %LOCALAPPDATA% wins over %USERPROFILE%.
        _map = map
            .Where(m => !string.IsNullOrWhiteSpace(m.Value))
            .Select(m => (m.Token.ToUpperInvariant(), PathUtil.Normalize(m.Value)))
            .OrderByDescending(m => m.Item2.Length)
            .ToList();
    }

    public static PathTokens FromSystem(ISystemInfo sys)
    {
        var list = new List<(string, string)>
        {
            ("%LOCALAPPDATA%", sys.LocalAppData),
            ("%APPDATA%", sys.AppData),
            ("%USERPROFILE%", sys.UserProfile),
            ("%PROGRAMDATA%", sys.ProgramData),
            ("%PROGRAMFILES(X86)%", sys.ProgramFilesX86),
            ("%PROGRAMFILES%", sys.ProgramFiles),
        };
        // Documents and Saved Games get their own tokens so a OneDrive or D:\ redirection on either side still lines up.
        foreach (var kf in new[] { "Documents", "SavedGames" })
        {
            var v = sys.KnownFolder(kf);
            if (v is not null) list.Add(($"%{kf.ToUpperInvariant()}%", v));
        }
        list.Add(("%SYSTEMDRIVE%", sys.OsDrive));
        return new PathTokens(list);
    }

    /// <summary>Token and path pairs, longest path first.</summary>
    public IReadOnlyList<(string Token, string Value)> Pairs => _map;

    public static PathTokens FromDictionary(IReadOnlyDictionary<string, string> map) =>
        new(map.Select(kv => (kv.Key, kv.Value)));

    public Dictionary<string, string> ToDictionary() =>
        _map.ToDictionary(m => m.Token, m => m.Value, StringComparer.OrdinalIgnoreCase);

    public string Tokenize(string path)
    {
        var p = PathUtil.Normalize(path);
        foreach (var (token, value) in _map)
        {
            if (p.Equals(value, StringComparison.OrdinalIgnoreCase)) return token;
            var prefix = value.EndsWith('\\') ? value : value + "\\";
            if (p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return token + "\\" + p[prefix.Length..];
        }
        return p;
    }

    public string Expand(string tokenPath)
    {
        var p = tokenPath;
        foreach (var (token, value) in _map)
        {
            var idx = p.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
                p = p[..idx] + value.TrimEnd('\\') + p[(idx + token.Length)..];
        }
        return PathUtil.Normalize(p);
    }

    /// <summary>
    /// Rewrites an absolute path captured on the old install so it points at the same place on the new one
    /// (spec §6 pathRewrite): tokenize with the old map, expand with the new.
    /// </summary>
    public static string Rewrite(string path, PathTokens oldMap, PathTokens newMap) =>
        newMap.Expand(oldMap.Tokenize(path));
}
