using Rekit.Core.Report;

namespace Rekit.Engine.Restore;

/// <summary>restore\report.html: captured vs restored, what failed and what's left for you (spec §10 step 8).</summary>
public static class RestoreReport
{
    public static ReportDocument Build(RestoreContext ctx, RestoreState state)
    {
        var m = ctx.Manifest;
        var doc = new ReportDocument { Title = "Rekit restore report" };
        int Count(StepStatus s) => state.Steps.Count(x => x.Status == s);
        doc.P($"Bundle from {m.Machine.Name}, captured {m.CapturedAt:yyyy-MM-dd HH:mm} UTC. Restore started {state.StartedAt:yyyy-MM-dd HH:mm} UTC, {state.Runs} run(s), last update {state.UpdatedAt:yyyy-MM-dd HH:mm} UTC.");
        doc.P($"{Count(StepStatus.Done)} done, {Count(StepStatus.Skipped)} already in place, {Count(StepStatus.Failed)} failed, {Count(StepStatus.NeedsUser)} need you, {Count(StepStatus.Deferred)} waiting, {Count(StepStatus.Pending)} not run yet.");

        doc.H2("Sign back in, in this order");
        doc.P(Docs.SignInList.Why);
        doc.Checklist(Docs.SignInList.Build(m, Priority.PriorityList.Load(ctx.Fs, ctx.Bundle)));

        var leftover = state.Steps.Where(s => s.Status is StepStatus.Failed or StepStatus.NeedsUser or StepStatus.Deferred or StepStatus.Pending).ToList();
        if (leftover.Count > 0)
        {
            doc.H2("Left for you");
            doc.Checklist(leftover.Select(s => $"{s.Title}: {Label(s.Status)}. {s.Message}{(s.Link is null ? "" : " " + s.Link)}"));
        }

        var manual = m.Apps.Where(a => a.Source == "manual").ToList();
        if (manual.Count > 0)
        {
            doc.H2("Reinstall by hand");
            doc.Checklist(manual.Select(a => a.Name + (a.Link is null ? "" : " " + a.Link)));
        }

        foreach (var phase in state.Steps.GroupBy(s => s.Phase))
        {
            doc.H2(phase.Key);
            doc.Table(["Step", "Result", "Notes"], phase.Select(s => new[] { s.Title, Label(s.Status), s.Message ?? "" }));
        }

        var changes = ctx.Changes.Changes.Where(c => !c.Reverted).ToList();
        if (changes.Count > 0)
        {
            doc.H2("Settings Rekit changed");
            doc.P($"{changes.Count} change(s), each logged with its earlier value in restore\\changes.json. To undo them all: Rekit.exe --revert-settings --bundle \"{ctx.Bundle.Root}\"");
        }
        return doc;
    }

    public static string Label(StepStatus s) => s switch
    {
        StepStatus.Done => "done",
        StepStatus.Skipped => "already in place",
        StepStatus.Failed => "failed",
        StepStatus.NeedsUser => "needs you",
        StepStatus.Deferred => "waiting",
        StepStatus.Running => "interrupted",
        _ => "not run yet",
    };
}
