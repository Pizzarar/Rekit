using System.Text.Json;

namespace Rebuild.Inventory.Parsing;

public sealed record WingetExportPackage(string Id, string? Version, string SourceName, string? SourceIdentifier);

public sealed record WingetExport(IReadOnlyList<WingetExportPackage> Packages, string? WinGetVersion);

/// <summary>Parses the JSON written by <c>winget export -o apps.json --include-versions</c>.</summary>
public static class WingetExportParser
{
    public static WingetExport Parse(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        var root = doc.RootElement;
        var list = new List<WingetExportPackage>();
        if (root.TryGetProperty("Sources", out var sources) && sources.ValueKind == JsonValueKind.Array)
        {
            foreach (var src in sources.EnumerateArray())
            {
                string name = "winget";
                string? ident = null;
                if (src.TryGetProperty("SourceDetails", out var det))
                {
                    if (det.TryGetProperty("Name", out var n) && n.ValueKind == JsonValueKind.String) name = n.GetString()!;
                    if (det.TryGetProperty("Identifier", out var i) && i.ValueKind == JsonValueKind.String) ident = i.GetString();
                }
                if (!src.TryGetProperty("Packages", out var pkgs) || pkgs.ValueKind != JsonValueKind.Array) continue;
                foreach (var p in pkgs.EnumerateArray())
                {
                    if (!p.TryGetProperty("PackageIdentifier", out var id) || id.ValueKind != JsonValueKind.String) continue;
                    string? ver = p.TryGetProperty("Version", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                    list.Add(new WingetExportPackage(id.GetString()!, ver, name, ident));
                }
            }
        }
        string? wv = root.TryGetProperty("WinGetVersion", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString() : null;
        return new WingetExport(list, wv);
    }
}
