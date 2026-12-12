using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rekit.Engine.Restore;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum StepStatus
{
    Pending,
    Running,
    Done,
    /// <summary>Nothing to do: already installed, already up to date, or not applicable.</summary>
    Skipped,
    Failed,
    /// <summary>A step only you can do (sign in, pick a folder in a launcher). Listed on the checklist.</summary>
    NeedsUser,
    /// <summary>Waiting on something else (the NVIDIA driver, a reboot). Tried again on the next run.</summary>
    Deferred,
}

public sealed class StepState
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Phase { get; set; } = "";
    public StepStatus Status { get; set; }
    public int Attempts { get; set; }
    public string? Message { get; set; }
    /// <summary>Log excerpt for failures.</summary>
    public string? Detail { get; set; }
    public string? Link { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }

    [JsonIgnore] public bool IsFinal => Status is StepStatus.Done or StepStatus.Skipped or StepStatus.NeedsUser or StepStatus.Failed;
}

/// <summary>state.json in the bundle: one record per step, saved after every change so a reboot or crash resumes (spec §10).</summary>
public sealed class RestoreState
{
    public int Schema { get; set; } = 1;
    /// <summary>Capture time of the manifest this state belongs to; a different bundle starts fresh.</summary>
    public DateTime ManifestCapturedAt { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int Runs { get; set; }
    /// <summary>Runs that only retried deferred steps; capped so the resume task doesn't nag forever.</summary>
    public int DeferredRetries { get; set; }
    public bool Finished { get; set; }
    public List<StepState> Steps { get; set; } = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string Serialize() => JsonSerializer.Serialize(this, Json);
    public static RestoreState Load(string json) => JsonSerializer.Deserialize<RestoreState>(json, Json) ?? new RestoreState();

    public StepState? Find(string id) => Steps.FirstOrDefault(s => s.Id == id);
}
