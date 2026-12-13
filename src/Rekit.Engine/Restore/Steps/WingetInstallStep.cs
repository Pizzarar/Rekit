using Rekit.Core.Manifest;
using Rekit.Engine.Tools;

namespace Rekit.Engine.Restore.Steps;

/// <summary>Tier A (winget) and Tier B (msstore) installs, one step per app so a reboot resumes mid-list.</summary>
public sealed class WingetInstallStep : RestoreStep
{
    private readonly ManifestApp _app;

    public WingetInstallStep(ManifestApp app, string? phase = null)
        : base("winget:" + app.Id, "Install " + app.Name, phase ?? (app.Category == "runtime" ? Phases.Runtimes : Phases.Apps))
    {
        _app = app;
        DependsOn.Add(PreflightStep.StepId);
    }

    public ManifestApp App => _app;
    private string Source => _app.Source == "msstore" ? "msstore" : "winget";

    public override string Describe(RestoreContext ctx) =>
        $"winget {string.Join(' ', Winget.InstallArgs(_app.Id, Source, _app.Version))} (skipped when winget already lists it)";

    public override async Task<StepOutcome> RunAsync(RestoreContext ctx, CancellationToken ct)
    {
        var list = await ctx.Proc.RunAsync("winget", Winget.ListArgs(_app.Id, Source), TimeSpan.FromMinutes(2), ct);
        if (list.Started && Winget.ListShowsInstalled(list.ExitCode, list.StdOut, _app.Id))
            return StepOutcome.Skipped("Already installed.");

        var r = await ctx.Proc.RunAsync("winget", Winget.InstallArgs(_app.Id, Source, _app.Version), TimeSpan.FromMinutes(45), ct);
        if (!r.Started) return StepOutcome.Failed("winget couldn't start: " + r.StartError);
        if (r.TimedOut) return StepOutcome.Failed("The install didn't finish within 45 minutes.", r.StdOut + r.StdErr);
        if (r.ExitCode == 0) return StepOutcome.Done("Installed" + (_app.Version is null ? "." : $" version {_app.Version}."));
        if (Winget.IsAlreadyInstalled(r.ExitCode)) return StepOutcome.Skipped("Already installed.");
        if (Winget.IsReboot(r.ExitCode)) return StepOutcome.Done("Installed; Windows needs a restart to finish it.", reboot: true);

        var link = _app.Source == "msstore" ? "ms-windows-store://pdp/?productid=" + _app.Id : null;
        return StepOutcome.Failed(Winget.ExplainExit(r.ExitCode), r.StdOut + "\n" + r.StdErr, link);
    }
}
