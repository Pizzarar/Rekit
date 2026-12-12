using System.Text.Json;
using System.Text.Json.Serialization;
using Rekit.Core.Abstractions;

namespace Rekit.Engine.Restore;

/// <summary>
/// restore\changes.json: every setting Rekit changed, with the value it had before (spec §12). "Revert settings"
/// walks it backwards.
/// </summary>
public sealed class ChangeLog
{
    public List<Change> Changes { get; set; } = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public string Serialize() => JsonSerializer.Serialize(this, Json);
    public static ChangeLog Load(string json) => JsonSerializer.Deserialize<ChangeLog>(json, Json) ?? new ChangeLog();
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ChangeType
{
    Registry,
    KnownFolder,
    PowerPlan,
    Nvidia,
}

public sealed class Change
{
    public ChangeType Type { get; set; }
    public DateTime At { get; set; }
    public string Step { get; set; } = "";
    // Registry
    public string? Hive { get; set; }
    public string? Path { get; set; }
    public string? Name { get; set; }
    public RegKind? OldKind { get; set; }
    /// <summary>Old value as text; null when the value didn't exist (revert deletes it).</summary>
    public string? OldValue { get; set; }
    public RegKind? NewKind { get; set; }
    public string? NewValue { get; set; }
    // Known folder / power plan / NVIDIA
    public string? Old { get; set; }
    public string? New { get; set; }
    public bool Reverted { get; set; }
}
