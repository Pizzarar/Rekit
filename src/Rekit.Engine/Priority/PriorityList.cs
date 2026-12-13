using System.Text.Json;
using System.Text.Json.Serialization;
using Rekit.Engine.Bundle;

namespace Rekit.Engine.Priority;

public sealed class PriorityApp
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>winget or msstore.</summary>
    public string Source { get; set; } = "winget";
    /// <summary>Shown on the sign-in checklist (Bitwarden's browser extension, for example).</summary>
    public string? Note { get; set; }
}

public sealed class PriorityFile
{
    [JsonPropertyOrder(-1)]
    public string About { get; set; } = "Apps Rekit installs first on restore, in this order, before anything else. Edit freely: add {\"id\": \"<winget id>\", \"name\": \"...\"}, remove lines, or reorder. Ids come from 'winget search'.";
    public List<PriorityApp> Apps { get; set; } = new();
}

/// <summary>
/// priority.json in the bundle: the apps to install straight after the pre-flight check so you can start signing in
/// while the rest installs. Defaults to Steam and Bitwarden. Capture writes it once and never overwrites your edits.
/// </summary>
public static class PriorityList
{
    public static List<PriorityApp> Defaults() =>
    [
        new() { Id = "Valve.Steam", Name = "Steam" },
        new() { Id = "Bitwarden.Bitwarden", Name = "Bitwarden", Note = "Add the Bitwarden extension to each browser too (from the browser's own extension store) and sign in to it." },
    ];

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize(List<PriorityApp> apps) => JsonSerializer.Serialize(new PriorityFile { Apps = apps }, Json);

    public static List<PriorityApp> Parse(string text)
    {
        var f = JsonSerializer.Deserialize<PriorityFile>(text, Json) ?? new PriorityFile();
        return f.Apps
            .Where(a => !string.IsNullOrWhiteSpace(a.Id))
            .Select(a => { a.Id = a.Id.Trim(); a.Name = string.IsNullOrWhiteSpace(a.Name) ? a.Id : a.Name.Trim(); a.Source = a.Source?.Trim().ToLowerInvariant() == "msstore" ? "msstore" : "winget"; return a; })
            .DistinctBy(a => a.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>The bundle's list; the defaults when the file is missing. A broken file falls back to the defaults and says so.</summary>
    public static List<PriorityApp> Load(IFileSystem fs, BundleLayout b, Action<string>? log = null)
    {
        if (!fs.FileExists(b.Priority)) return Defaults();
        try { return Parse(fs.ReadAllText(b.Priority)); }
        catch (Exception ex)
        {
            log?.Invoke("priority.json couldn't be read, so Steam and Bitwarden go first as usual: " + ex.Message);
            return Defaults();
        }
    }
}

/// <summary>Writes priority.json with the defaults if the bundle doesn't have one yet.</summary>
public sealed class PriorityPart : IBundlePart
{
    public string Name => "Write the install-first list (priority.json)";
    public bool Enabled(BundleContext ctx) => ctx.Options.WritePriority;

    public Task RunAsync(BundleContext ctx, CancellationToken ct)
    {
        if (!ctx.Fs.FileExists(ctx.Bundle.Priority))
            ctx.Fs.WriteAllText(ctx.Bundle.Priority, PriorityList.Serialize(PriorityList.Defaults()));
        ctx.Info.PriorityFile = ctx.Bundle.Relative(ctx.Bundle.Priority);
        return Task.CompletedTask;
    }
}
