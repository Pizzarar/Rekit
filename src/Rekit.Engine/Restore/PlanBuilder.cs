using Rekit.Engine.Restore.Steps;

namespace Rekit.Engine.Restore;

/// <summary>Turns the manifest into the step list (spec §10). The engine sorts it by phase.</summary>
public static class PlanBuilder
{
    public static List<RestoreStep> Build(RestoreContext ctx)
    {
        var m = ctx.Manifest;
        var b = m.Bundle;
        var steps = new List<RestoreStep> { new PreflightStep() };

        foreach (var app in m.Apps.Where(a => a.Source is "winget" or "msstore"))
            steps.Add(new WingetInstallStep(app));

        if (b is not null)
        {
            steps.AddRange(b.Installers.Select(i => new InstallerStep(i)));
            steps.AddRange(b.Portable.Select(p => new PortableStep(p)));
            steps.AddRange(b.UserData.Select(u => new UserFolderStep(u)));
            steps.AddRange(b.Configs.Where(c => c.Skipped is null).Select(c => new ConfigStep(c)));
        }

        foreach (var extra in Extra) steps.AddRange(extra(ctx));
        return steps;
    }

    /// <summary>Step sources added by later code (settings, NVIDIA, libraries).</summary>
    internal static readonly List<Func<RestoreContext, IEnumerable<RestoreStep>>> Extra = new();
}
