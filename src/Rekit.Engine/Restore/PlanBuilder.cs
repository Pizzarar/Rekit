using Rekit.Core.Manifest;
using Rekit.Engine.Priority;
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

        // Install-first list: Steam, Bitwarden ... straight after pre-flight, in the list's order.
        var first = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in PriorityList.Load(ctx.Fs, ctx.Bundle, ctx.Log))
        {
            var app = m.Apps.FirstOrDefault(a => a.Id.Equals(p.Id, StringComparison.OrdinalIgnoreCase) && a.Source is "winget" or "msstore")
                      ?? new ManifestApp { Id = p.Id, Name = p.Name, Source = p.Source, Tier = p.Source == "msstore" ? "B" : "A" };
            if (!first.Add(app.Id)) continue;
            steps.Add(new WingetInstallStep(app, Phases.Priority));
        }

        foreach (var app in m.Apps.Where(a => a.Source is "winget" or "msstore" && !first.Contains(a.Id)))
            steps.Add(new WingetInstallStep(app));

        if (b is not null)
        {
            steps.AddRange(b.Installers.Select(i => new InstallerStep(i)));
            steps.AddRange(b.Portable.Select(p => new PortableStep(p)));
            steps.AddRange(b.UserData.Select(u => new UserFolderStep(u)));
            steps.AddRange(b.Configs.Where(c => c.Skipped is null).Select(c => new ConfigStep(c)));
        }

        if (b?.Firefox is not null) steps.Add(new FirefoxRestoreStep());
        steps.AddRange(m.UserFolders.Where(KnownFolderStep.Applies).Select(f => new KnownFolderStep(f)));
        if (b?.SettingsFile is not null) steps.Add(new SettingsStep());
        if (b?.NvidiaFile is not null) steps.Add(new NvidiaStep());
        foreach (var lib in m.Libraries)
            steps.Add(lib.Launcher == "steam" ? new SteamLibraryStep(lib) : new LauncherGuideStep(lib));

        foreach (var extra in Extra) steps.AddRange(extra(ctx));
        return steps;
    }

    /// <summary>Step sources added by later code (settings, NVIDIA, libraries).</summary>
    internal static readonly List<Func<RestoreContext, IEnumerable<RestoreStep>>> Extra = new();
}
