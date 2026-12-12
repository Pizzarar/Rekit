using Rekit.Core.Manifest;
using Rekit.Engine.Capture;

namespace Rekit.Engine.Restore.Steps;

/// <summary>Tier C: runs a bundled, hash-checked vendor installer. Per-user installers run without admin rights (spec §10).</summary>
public sealed class InstallerStep : RestoreStep
{
    private readonly BundledInstaller _i;

    public InstallerStep(BundledInstaller i) : base("installer:" + i.RecipeId, "Install " + i.Name, Phases.Installers)
    {
        _i = i;
        DependsOn.Add(PreflightStep.StepId);
    }

    private bool IsMsi => _i.File.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);

    public (string File, string Args) Command(string path) => IsMsi
        ? ("msiexec.exe", $"/i \"{path}\" /qn /norestart" + (string.IsNullOrWhiteSpace(_i.Args) ? "" : " " + _i.Args))
        : (path, _i.Args ?? "");

    public override string Describe(RestoreContext ctx)
    {
        var (f, a) = Command(ctx.Bundle.Path(_i.File));
        return $"Check the SHA-256, then run {f} {a}{(_i.Scope == "user" ? " as you, without admin" : "")} (skipped when \"{_i.DetectName}\" is already installed).";
    }

    public override async Task<StepOutcome> RunAsync(RestoreContext ctx, CancellationToken ct)
    {
        if (_i.DetectName is not null && InstallerDetect.IsInstalled(ctx.Reg, _i.DetectName)) return StepOutcome.Skipped("Already installed.");
        var path = ctx.Bundle.Path(_i.File);
        if (!ctx.Fs.FileExists(path)) return StepOutcome.Failed($"The installer {_i.File} is missing from the bundle.");
        var hash = ctx.Fs.Sha256(path);
        if (!hash.Equals(_i.Sha256, StringComparison.OrdinalIgnoreCase))
            return StepOutcome.Failed("The installer in the bundle doesn't match the hash recorded at capture, so Rekit won't run it. The file may be damaged; download it again from the vendor.");

        var (file, args) = Command(path);
        var timeout = TimeSpan.FromMinutes(45);
        var r = _i.Scope == "user"
            ? await ctx.Platform.RunDeElevatedAsync(file, args, timeout, ct)
            : await ctx.Proc.RunAsync(file, Windows.WindowsArgs.Split(args), timeout, ct);
        if (!r.Started) return StepOutcome.Failed("The installer didn't start: " + r.StartError);
        if (r.TimedOut) return StepOutcome.Failed("The installer didn't finish within 45 minutes.");
        return r.ExitCode switch
        {
            0 => StepOutcome.Done("Installed."),
            3010 or 1641 => StepOutcome.Done("Installed; Windows needs a restart to finish it.", reboot: true),
            1602 => StepOutcome.Failed("The installer was cancelled."),
            _ => StepOutcome.Failed($"The installer exited with code {r.ExitCode}.", r.StdOut + r.StdErr),
        };
    }
}
