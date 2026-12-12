using System.Text;

namespace Rebuild.Inventory.Parsing;

/// <summary>A Valve KeyValues node: either a string value or a child object.</summary>
public sealed class VdfNode
{
    public string? Value { get; }
    public List<KeyValuePair<string, VdfNode>> Children { get; } = new();
    public bool IsObject => Value is null;

    public VdfNode(string? value = null) => Value = value;

    public VdfNode? this[string key] =>
        Children.FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase)).Value;

    public string? Str(string key) => this[key]?.Value;
}

/// <summary>
/// Parser for Valve's text KeyValues format (libraryfolders.vdf, appmanifest_*.acf).
/// Handles quoted and unquoted tokens, // comments, escapes and conditional [$WIN32] tags (ignored).
/// </summary>
public static class Vdf
{
    public static VdfNode Parse(string text)
    {
        var tokens = Tokenize(text);
        var pos = 0;
        var root = new VdfNode();
        ParseObject(tokens, ref pos, root, topLevel: true);
        return root;
    }

    private static void ParseObject(List<(string Text, bool Quoted)> t, ref int pos, VdfNode node, bool topLevel)
    {
        while (pos < t.Count)
        {
            var (key, quoted) = t[pos];
            if (!quoted && key == "}")
            {
                pos++;
                if (topLevel) continue; // tolerate stray braces
                return;
            }
            if (!quoted && key == "{") { pos++; continue; } // malformed; skip
            pos++;
            if (pos >= t.Count) { node.Children.Add(new(key, new VdfNode(""))); return; }
            var (next, nq) = t[pos];
            if (!nq && next == "{")
            {
                pos++;
                var child = new VdfNode();
                ParseObject(t, ref pos, child, topLevel: false);
                node.Children.Add(new(key, child));
            }
            else
            {
                pos++;
                node.Children.Add(new(key, new VdfNode(next)));
            }
            // Skip conditional tags like [$WIN32].
            while (pos < t.Count && !t[pos].Quoted && t[pos].Text.StartsWith('[')) pos++;
        }
    }

    private static List<(string, bool)> Tokenize(string s)
    {
        var list = new List<(string, bool)>();
        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (char.IsWhiteSpace(c) || c == '\uFEFF') { i++; continue; }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
            {
                while (i < s.Length && s[i] != '\n') i++;
                continue;
            }
            if (c == '{' || c == '}') { list.Add((c.ToString(), false)); i++; continue; }
            if (c == '"')
            {
                i++;
                var sb = new StringBuilder();
                while (i < s.Length && s[i] != '"')
                {
                    if (s[i] == '\\' && i + 1 < s.Length)
                    {
                        var n = s[i + 1];
                        sb.Append(n switch { 'n' => '\n', 't' => '\t', '\\' => '\\', '"' => '"', _ => n });
                        i += 2;
                        continue;
                    }
                    sb.Append(s[i++]);
                }
                i++; // closing quote
                list.Add((sb.ToString(), true));
                continue;
            }
            var start = i;
            while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] != '{' && s[i] != '}' && s[i] != '"') i++;
            list.Add((s[start..i], false));
        }
        return list;
    }
}

public sealed record SteamLibraryFolder(string Path, IReadOnlyDictionary<string, long> AppSizes);

public sealed record SteamAppManifest(string AppId, string Name, string InstallDir, long SizeOnDisk);

public static class SteamFiles
{
    /// <summary>Reads both the current ("libraryfolders" with path/apps) and the pre-2021 ("LibraryFolders" "1" "D:\\...") formats.</summary>
    public static List<SteamLibraryFolder> ParseLibraryFolders(string text)
    {
        var root = Vdf.Parse(text);
        var lf = root["libraryfolders"] ?? root.Children.FirstOrDefault().Value;
        var result = new List<SteamLibraryFolder>();
        if (lf is null || !lf.IsObject) return result;
        foreach (var (key, node) in lf.Children)
        {
            if (!int.TryParse(key, out _)) continue;
            if (node.IsObject)
            {
                var path = node.Str("path");
                if (string.IsNullOrWhiteSpace(path)) continue;
                var apps = new Dictionary<string, long>();
                var appsNode = node["apps"];
                if (appsNode is { IsObject: true })
                    foreach (var (appId, size) in appsNode.Children)
                        apps[appId] = long.TryParse(size.Value, out var n) ? n : 0;
                result.Add(new SteamLibraryFolder(path.Replace('/', '\\'), apps));
            }
            else if (!string.IsNullOrWhiteSpace(node.Value))
            {
                result.Add(new SteamLibraryFolder(node.Value.Replace('/', '\\'), new Dictionary<string, long>()));
            }
        }
        return result;
    }

    public static SteamAppManifest? ParseAppManifest(string text)
    {
        var root = Vdf.Parse(text);
        var app = root["AppState"];
        if (app is null) return null;
        return new SteamAppManifest(
            app.Str("appid") ?? "",
            app.Str("name") ?? "",
            app.Str("installdir") ?? "",
            long.TryParse(app.Str("SizeOnDisk"), out var n) ? n : 0);
    }
}
