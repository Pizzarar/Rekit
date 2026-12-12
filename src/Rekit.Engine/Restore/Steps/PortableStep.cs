using Rekit.Core.Manifest;
using Rekit.Engine.Tools;

namespace Rekit.Engine.Restore.Steps;

/// <summary>Tier E: copies a portable app back to where it was (same place in the new profile).</summary>
public sealed class PortableStep : RestoreStep
{
    private readonly BundledPortable _p;

    public PortableStep(BundledPortable p) : base("portable:" + p.AppId, "Put back " + p.Name, Phases.Portable) => _p = p;

    private string Target(RestoreContext ctx) => ctx.Expand(_p.Path);

    public override string Describe(RestoreContext ctx) => _p.BundleDir is null
        ? $"Check {Target(ctx)} is still there (it was on a drive the reinstall keeps)."
        : $"robocopy {_p.BundleDir} to {Target(ctx)}, keeping any newer files already there.";

    public override async Task<StepOutcome> RunAsync(RestoreContext ctx, CancellationToken ct)
    {
        var target = Target(ctx);
        if (_p.BundleDir is null)
            return ctx.Fs.DirectoryExists(target)
                ? StepOutcome.Skipped("Still in place on its own drive.")
                : StepOutcome.NeedsUser($"{target} wasn't found. Was its drive unplugged or renamed?");
        var r = await Robocopy.RunAsync(ctx.Proc, ctx.Bundle.Path(_p.BundleDir), target, ctx.Bundle.Path(@"logs\robocopy-restore.log"), true, null, null, ct);
        return r.Success ? StepOutcome.Done($"Copied to {target}. Pin or shortcut it yourself if you had one.") : StepOutcome.Failed(r.Summary, r.Error);
    }
}
