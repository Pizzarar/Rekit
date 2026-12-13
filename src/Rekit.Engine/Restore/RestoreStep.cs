namespace Rekit.Engine.Restore;

public sealed record StepOutcome(StepStatus Status, string Message, string? Detail = null, string? Link = null, bool RebootRequired = false)
{
    public static StepOutcome Done(string message, bool reboot = false) => new(StepStatus.Done, message, RebootRequired: reboot);
    public static StepOutcome Skipped(string message) => new(StepStatus.Skipped, message);
    public static StepOutcome Failed(string message, string? detail = null, string? link = null) => new(StepStatus.Failed, message, detail, link);
    public static StepOutcome NeedsUser(string message, string? link = null) => new(StepStatus.NeedsUser, message, null, link);
    public static StepOutcome Deferred(string message) => new(StepStatus.Deferred, message);
}

/// <summary>
/// One node of the restore graph (spec §10). Every step checks before it acts, so running it twice is safe.
/// </summary>
public abstract class RestoreStep
{
    protected RestoreStep(string id, string title, string phase)
    {
        Id = id;
        Title = title;
        Phase = phase;
    }

    public string Id { get; }
    public string Title { get; }
    /// <summary>Phase name, also the sort order: see <see cref="Phases"/>.</summary>
    public string Phase { get; }
    /// <summary>Soft dependencies: run after these. A failed dependency doesn't block (spec: never block).</summary>
    public List<string> DependsOn { get; } = new();
    /// <summary>False for steps where a second try can't help (a user step, a missing file).</summary>
    public virtual bool RetryOnFailure => true;

    /// <summary>What it would do, for the dry run.</summary>
    public abstract string Describe(RestoreContext ctx);

    public abstract Task<StepOutcome> RunAsync(RestoreContext ctx, CancellationToken ct);
}

public static class Phases
{
    public const string Preflight = "Pre-flight";
    /// <summary>The install-first list (priority.json): Steam, Bitwarden ... so signing in can start early.</summary>
    public const string Priority = "Install first";
    public const string Runtimes = "Runtimes";
    public const string Apps = "Apps";
    public const string Installers = "Installers";
    public const string Portable = "Portable apps";
    public const string UserFolders = "User folders";
    public const string Configs = "App configs";
    public const string Settings = "Windows settings";
    public const string Nvidia = "NVIDIA settings";
    public const string Libraries = "Game libraries";
    public const string Finish = "Finish";

    public static readonly string[] Order = [Preflight, Priority, Runtimes, Apps, Installers, Portable, UserFolders, Configs, Settings, Nvidia, Libraries, Finish];

    public static int Rank(string phase)
    {
        var i = Array.IndexOf(Order, phase);
        return i < 0 ? Order.Length : i;
    }
}
