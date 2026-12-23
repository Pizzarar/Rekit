using Rekit.Core.Abstractions;

namespace Rekit.Engine.Restore;

public sealed class RestoreRunOptions
{
    /// <summary>Failed steps get another go (the "Retry failed" button).</summary>
    public bool RetryFailed { get; set; }
    /// <summary>Started by the sign-in task after a reboot.</summary>
    public bool IsResume { get; set; }
    /// <summary>Command the resume task runs. Null: don't register one (tests, dry run).</summary>
    public string? ResumeExe { get; set; }
    public string? ResumeArgs { get; set; }
    public int MaxDeferredRetries { get; set; } = 3;
}

public sealed record RestoreResult(int Done, int Skipped, int Failed, int NeedsUser, int Deferred, bool RebootNeeded, bool ResumeRegistered)
{
    public bool Finished => Deferred == 0 && !RebootNeeded;
}

/// <summary>
/// Runs restore steps in dependency order, one at a time (Windows Installer allows one install at once),
/// saving state.json after every change. Failures never block: retry once, mark failed, move on (spec §10).
/// </summary>
public sealed class RestoreEngine
{
    private readonly RestoreContext _ctx;
    private readonly List<RestoreStep> _steps;

    public RestoreEngine(RestoreContext ctx, IEnumerable<RestoreStep> steps)
    {
        _ctx = ctx;
        _steps = Order(steps.ToList());
        State = LoadState();
    }

    public RestoreState State { get; private set; }
    public IReadOnlyList<RestoreStep> Steps => _steps;
    public event Action<StepState>? StepChanged;

    /// <summary>Phase order first, then dependencies, then the order the plan listed them.</summary>
    public static List<RestoreStep> Order(List<RestoreStep> steps)
    {
        var index = steps.Select((s, i) => (s, i)).ToDictionary(x => x.s.Id, x => x.i);
        var sorted = steps.OrderBy(s => Phases.Rank(s.Phase)).ThenBy(s => index[s.Id]).ToList();
        var result = new List<RestoreStep>();
        var placed = new HashSet<string>();
        var remaining = new List<RestoreStep>(sorted);
        while (remaining.Count > 0)
        {
            var next = remaining.FirstOrDefault(s => s.DependsOn.All(d => placed.Contains(d) || !index.ContainsKey(d))) ?? remaining[0]; // cycle: take the first
            remaining.Remove(next);
            result.Add(next);
            placed.Add(next.Id);
        }
        return result;
    }

    private RestoreState LoadState()
    {
        RestoreState? s = null;
        if (_ctx.Fs.FileExists(_ctx.Bundle.State))
        {
            try { s = RestoreState.Load(_ctx.Fs.ReadAllText(_ctx.Bundle.State)); }
            catch (Exception ex) { _ctx.Log("state.json was unreadable and was started fresh: " + ex.Message); }
        }
        if (s is null || s.ManifestCapturedAt != _ctx.Manifest.CapturedAt)
            s = new RestoreState { ManifestCapturedAt = _ctx.Manifest.CapturedAt, StartedAt = DateTime.UtcNow };

        // Keep the plan's order; carry over what earlier runs recorded.
        var merged = new List<StepState>();
        foreach (var step in _steps)
        {
            var old = s.Find(step.Id);
            merged.Add(old is null
                ? new StepState { Id = step.Id, Title = step.Title, Phase = step.Phase }
                : Refresh(old, step));
        }
        s.Steps = merged;
        return s;
    }

    private static StepState Refresh(StepState old, RestoreStep step)
    {
        old.Title = step.Title;
        old.Phase = step.Phase;
        if (old.Status == StepStatus.Running) old.Status = StepStatus.Pending; // a crash or reboot mid-step: try again
        return old;
    }

    private void Save()
    {
        State.UpdatedAt = DateTime.UtcNow;
        if (_ctx.DryRun) return;
        _ctx.Fs.EnsureParent(_ctx.Bundle.State);
        _ctx.Fs.WriteAllText(_ctx.Bundle.State, State.Serialize());
    }

    /// <summary>
    /// Between steps, a failed save is no reason to stop: the next one catches up. The first and last saves of a run
    /// still have to work, or a restart could repeat the same steps forever.
    /// </summary>
    private void SaveProgress()
    {
        try { Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _ctx.Log("Couldn't save progress, carrying on: " + ex.Message);
        }
    }

    public void WriteReport()
    {
        try
        {
            var doc = RestoreReport.Build(_ctx, State);
            _ctx.Fs.WriteAllText(_ctx.Bundle.RestoreReportMd, doc.ToMarkdown());
            _ctx.Fs.WriteAllText(_ctx.Bundle.RestoreReportHtml, doc.ToHtml());
        }
        catch (Exception ex) { _ctx.Log("Couldn't write the restore report: " + ex.Message); }
    }

    /// <summary>The dry run: what each step would do. Writes nothing but restore\plan.md.</summary>
    public string DescribePlan()
    {
        var lines = new List<string> { "# Rekit restore plan (dry run)", "", $"Bundle: {_ctx.Bundle.Root}", $"Captured {_ctx.Manifest.CapturedAt:yyyy-MM-dd HH:mm} UTC on {_ctx.Manifest.Machine.Name}", "" };
        string? phase = null;
        foreach (var step in _steps)
        {
            if (step.Phase != phase)
            {
                phase = step.Phase;
                lines.Add("");
                lines.Add("## " + phase);
            }
            var st = State.Find(step.Id);
            var prior = st is { Status: not StepStatus.Pending } ? $" _(last run: {st.Status.ToString().ToLowerInvariant()})_" : "";
            string desc;
            try { desc = step.Describe(_ctx); } catch (Exception ex) { desc = "(couldn't describe: " + ex.Message + ")"; }
            lines.Add($"- **{step.Title}**: {desc}{prior}");
        }
        return string.Join("\n", lines) + "\n";
    }

    public async Task<RestoreResult> RunAsync(RestoreRunOptions opt, CancellationToken ct = default)
    {
        if (_ctx.DryRun) throw new InvalidOperationException("Use DescribePlan for a dry run.");
        State.Runs++;
        var onlyDeferredLeft = State.Steps.All(s => s.IsFinal || s.Status == StepStatus.Deferred) && State.Steps.Any(s => s.Status == StepStatus.Deferred);
        if (onlyDeferredLeft) State.DeferredRetries++;
        if (opt.RetryFailed)
            foreach (var s in State.Steps.Where(s => s.Status is StepStatus.Failed or StepStatus.NeedsUser))
            {
                s.Status = StepStatus.Pending;
                s.Attempts = 0;
            }
        Save();

        var resumeRegistered = false;
        if (opt.ResumeExe is not null)
        {
            resumeRegistered = await _ctx.Platform.RegisterResumeAsync(opt.ResumeExe, opt.ResumeArgs ?? "", ct);
            _ctx.Log(resumeRegistered ? "Registered the sign-in task that resumes Rekit after a restart." : "Couldn't register the resume task; after a restart, run Rekit.exe again yourself.");
        }

        var reboot = false;
        var changed = false; // a step did something this run
        foreach (var step in _steps)
        {
            ct.ThrowIfCancellationRequested();
            var st = State.Find(step.Id)!;
            if (st.IsFinal) continue;

            var maxAttempts = step.RetryOnFailure ? 2 : 1;
            StepOutcome outcome;
            var attempt = 0;
            do
            {
                attempt++;
                st.Status = StepStatus.Running;
                st.Attempts++;
                st.StartedAt = DateTime.UtcNow;
                st.Message = attempt > 1 ? "Retrying" : null;
                SaveProgress();
                StepChanged?.Invoke(st);
                _ctx.Log($"[{step.Phase}] {step.Title}{(attempt > 1 ? " (retry)" : "")}");
                try
                {
                    outcome = await step.RunAsync(_ctx, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    st.Status = StepStatus.Pending;
                    st.Message = "Stopped";
                    SaveProgress();
                    StepChanged?.Invoke(st);
                    throw;
                }
                catch (Exception ex)
                {
                    outcome = StepOutcome.Failed(ex.Message, ex.ToString());
                }
            } while (outcome.Status == StepStatus.Failed && attempt < maxAttempts);

            st.Status = outcome.Status;
            st.Message = outcome.Message;
            st.Detail = outcome.Detail is null ? null : Tools.Robocopy.Tail(outcome.Detail, 2000);
            st.Link = outcome.Link;
            st.FinishedAt = DateTime.UtcNow;
            reboot |= outcome.RebootRequired;
            changed |= outcome.Status == StepStatus.Done;
            _ctx.Log($"  -> {outcome.Status}: {outcome.Message}");
            SaveProgress();
            StepChanged?.Invoke(st);
        }

        // Windows' own "reboot pending" flag only counts when this run changed something. Some PCs always have it set
        // (an updater queues a file rename at every start), and with automatic restarts that would loop forever.
        reboot |= changed && _ctx.Platform.IsRebootPending();
        var deferred = State.Steps.Count(s => s.Status == StepStatus.Deferred);
        var keepTask = reboot || (deferred > 0 && State.DeferredRetries < opt.MaxDeferredRetries);
        if (resumeRegistered && !keepTask)
        {
            await _ctx.Platform.UnregisterResumeAsync(ct);
            resumeRegistered = false;
        }
        State.Finished = !keepTask;
        WriteReport();
        Save();

        return new RestoreResult(
            State.Steps.Count(s => s.Status == StepStatus.Done),
            State.Steps.Count(s => s.Status == StepStatus.Skipped),
            State.Steps.Count(s => s.Status == StepStatus.Failed),
            State.Steps.Count(s => s.Status == StepStatus.NeedsUser),
            deferred, reboot, resumeRegistered);
    }

}
