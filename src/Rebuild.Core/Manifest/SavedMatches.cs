using System.Text.Json;
using Rebuild.Core.Models;
using Rebuild.Core.Text;

namespace Rebuild.Core.Manifest;

/// <summary>
/// Matches the user confirmed or corrected on the review screen, saved as matches.json in the output
/// folder so the next capture applies them automatically (spec §5).
/// </summary>
public sealed class SavedMatches
{
    public int Schema { get; set; } = 1;
    public List<SavedMatch> Matches { get; set; } = new();

    public static string KeyFor(string name, string? publisher) =>
        NameMatcher.Normalize(name) + "|" + NameMatcher.Normalize(publisher);

    public SavedMatch? Find(string name, string? publisher)
    {
        var key = KeyFor(name, publisher);
        return Matches.FirstOrDefault(m => m.Key == key);
    }

    public void Upsert(AppEntry app)
    {
        var key = KeyFor(app.Name, app.Publisher);
        Matches.RemoveAll(m => m.Key == key);
        Matches.Add(new SavedMatch
        {
            Key = key,
            Name = app.Name,
            Publisher = app.Publisher,
            WingetId = app.WingetId,
            Source = app.WingetSource,
            Tier = app.Tier.ToString(),
        });
    }

    public static SavedMatches Load(string json) =>
        JsonSerializer.Deserialize<SavedMatches>(json, ManifestSerializer.Options) ?? new SavedMatches();

    public string Serialize() => JsonSerializer.Serialize(this, ManifestSerializer.Options);
}

public sealed class SavedMatch
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Publisher { get; set; }
    /// <summary>Null means "no winget package, keep as manual".</summary>
    public string? WingetId { get; set; }
    public string? Source { get; set; }
    public string? Tier { get; set; }
}
