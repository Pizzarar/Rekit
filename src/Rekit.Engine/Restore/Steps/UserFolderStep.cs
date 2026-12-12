using Rekit.Core.Manifest;
using Rekit.Engine.Tools;

namespace Rekit.Engine.Restore.Steps;

/// <summary>Spec step 5b: copies a user folder back into the new profile with /XO (never overwrites a newer file).</summary>
public sealed class UserFolderStep : RestoreStep
{
    private readonly BundledUserFolder _u;

    public UserFolderStep(BundledUserFolder u) : base("userdata:" + u.Name, "Copy back " + u.Name, Phases.UserFolders) => _u = u;

    private string Target(RestoreContext ctx) =>
        ctx.Sys.KnownFolder(_u.Name) ?? PathUtil.Combine(ctx.Sys.UserProfile, _u.Name);

    public override string Describe(RestoreContext ctx) => $"robocopy {_u.Dir} to {Target(ctx)} ({_u.Files} files), keeping newer files already there.";

    public override async Task<StepOutcome> RunAsync(RestoreContext ctx, CancellationToken ct)
    {
        var src = ctx.Bundle.Path(_u.Dir);
        if (!ctx.Fs.DirectoryExists(src)) return StepOutcome.Failed($"{_u.Dir} is missing from the bundle.");
        var target = Target(ctx);
        var r = await Robocopy.RunAsync(ctx.Proc, src, target, ctx.Bundle.Path(@"logs\robocopy-restore.log"), true, null, null, ct);
        return r.Success ? StepOutcome.Done($"Copied to {target}.") : StepOutcome.Failed(r.Summary, r.Error);
    }
}
