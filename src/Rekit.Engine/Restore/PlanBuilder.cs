using Rekit.Engine.Restore.Steps;

namespace Rekit.Engine.Restore;

/// <summary>Turns the manifest into the ordered step list (spec §10). Later milestones add their steps here.</summary>
public static class PlanBuilder
{
    public static List<RestoreStep> Build(RestoreContext ctx)
    {
        var m = ctx.Manifest;
        var steps = new List<RestoreStep> { new PreflightStep() };

        foreach (var app in m.Apps.Where(a => a.Source is "winget" or "msstore"))
            steps.Add(new WingetInstallStep(app));

        foreach (var extra in Extensions)
            steps.AddRange(extra(ctx));

        return steps;
    }

    /// <summary>Step sources for installers, configs, settings and so on, in the order they were added.</summary>
    public static readonly List<Func<RestoreContext, IEnumerable<RestoreStep>>> Extensions = new();
}
