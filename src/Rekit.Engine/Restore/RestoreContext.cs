using Rekit.Core.Abstractions;
using Rekit.Core.Manifest;
using Rekit.Core.Nvidia;
using Rekit.Core.Paths;
using Rekit.Core.Settings;
using Rekit.Engine.Bundle;
using Rekit.Recipes;

namespace Rekit.Engine.Restore;

/// <summary>What to show in the password box. <paramref name="Confirm"/>: ask twice (setting a new password).</summary>
public sealed record SecretRequest(string Title, string Message, bool Confirm = false, string? Error = null);

/// <summary>Everything a restore step can touch. All of it is an interface so the engine runs on fakes in tests.</summary>
public sealed class RestoreContext
{
    public required BundleLayout Bundle { get; init; }
    public required RekitManifest Manifest { get; init; }
    public required IFileStore Fs { get; init; }
    public required IRegistry Reg { get; init; }
    public required IProcessRunner Proc { get; init; }
    public required ISystemInfo Sys { get; init; }
    public required IPlatform Platform { get; init; }
    public required INvidiaDrs Nvidia { get; init; }
    public RecipeSet Recipes { get; init; } = new();
    public bool DryRun { get; init; }
    public Action<string> LogSink { get; init; } = _ => { };
    /// <summary>Waits between checks (Steam's first start). Tests pass a no-op.</summary>
    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = Task.Delay;
    /// <summary>
    /// Asks the person for a password (the Firefox backup's). Null when nobody can answer (a run with no window).
    /// Returns null when they cancel. The answer is used and dropped; it's never stored or logged.
    /// </summary>
    public Func<SecretRequest, string?>? AskSecret { get; init; }

    private PathTokens? _newTokens;
    public PathTokens NewTokens => _newTokens ??= PathTokens.FromSystem(Sys);

    private PathRewriter? _rewriter;
    public PathRewriter Rewriter => _rewriter ??= new PathRewriter(Manifest.Machine.Paths, NewTokens);

    public string Expand(string tokenPath) => NewTokens.Expand(tokenPath);

    public void Log(string line) => LogSink($"{DateTime.Now:HH:mm:ss} {line}");

    // ---- change log -------------------------------------------------------------------------

    private ChangeLog? _changes;
    public ChangeLog Changes
    {
        get
        {
            if (_changes is not null) return _changes;
            try { _changes = Fs.FileExists(Bundle.ChangeLog) ? ChangeLog.Load(Fs.ReadAllText(Bundle.ChangeLog)) : new ChangeLog(); }
            catch { _changes = new ChangeLog(); }
            return _changes;
        }
    }

    public void Record(Change c)
    {
        c.At = DateTime.UtcNow;
        Changes.Changes.Add(c);
        if (DryRun) return;
        Fs.EnsureParent(Bundle.ChangeLog);
        Fs.WriteAllText(Bundle.ChangeLog, Changes.Serialize());
    }

    /// <summary>Sets a registry value after logging what was there. Returns false when it already had that value.</summary>
    public bool SetRegistry(string step, RegHive hive, string path, string name, RegKind kind, string valueText)
    {
        var oldRaw = Reg.GetValue(hive, RegView.Registry64, path, name);
        var oldKind = oldRaw is null ? null : Reg.GetValueKind(hive, RegView.Registry64, path, name);
        var oldText = RegValues.ToText(oldRaw);
        if (oldText is not null && oldText == valueText && (oldKind is null || oldKind == kind)) return false;
        if (DryRun) return true;
        Record(new Change
        {
            Type = ChangeType.Registry, Step = step, Hive = RegValues.HiveName(hive), Path = path, Name = name,
            OldKind = oldKind, OldValue = oldText, NewKind = kind, NewValue = valueText,
        });
        Reg.SetValue(hive, RegView.Registry64, path, name, RegValues.FromText(valueText, kind), kind);
        return true;
    }
}
