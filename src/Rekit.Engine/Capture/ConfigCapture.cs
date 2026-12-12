using System.Text.Json;
using System.Text.Json.Serialization;
using Rekit.Recipes;

namespace Rekit.Engine.Capture;

/// <summary>configs\&lt;recipe&gt;\capture.json: what was captured and how to put it back, so restore doesn't need the recipe file.</summary>
public sealed class ConfigCapture
{
    public string RecipeId { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime CapturedAt { get; set; }
    public List<ConfigItem> Files { get; set; } = new();
    public List<ConfigReg> Registry { get; set; } = new();
    public List<ConfigOutput> Outputs { get; set; } = new();
    public RecipeRestore Restore { get; set; } = new();
    public List<string> Exclude { get; set; } = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string Serialize() => JsonSerializer.Serialize(this, Json);
    public static ConfigCapture Load(string json) => JsonSerializer.Deserialize<ConfigCapture>(json, Json) ?? new ConfigCapture();
}

public sealed class ConfigItem
{
    /// <summary>Where it lives, tokenized (%APPDATA%\Code\User\settings.json).</summary>
    public string Path { get; set; } = "";
    /// <summary>Folder inside the capture dir (files\APPDATA\Code\User\settings.json).</summary>
    public string Stored { get; set; } = "";
    public bool IsDirectory { get; set; }
    public int Files { get; set; }
}

public sealed class ConfigReg
{
    public string Key { get; set; } = "";
    public string Stored { get; set; } = "";
}

public sealed class ConfigOutput
{
    public string Command { get; set; } = "";
    public string Stored { get; set; } = "";
}
