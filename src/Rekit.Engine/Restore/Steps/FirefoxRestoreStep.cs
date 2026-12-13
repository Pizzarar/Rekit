using Rekit.Core.Secure;
using Rekit.Engine.Browsers;

namespace Rekit.Engine.Restore.Steps;

/// <summary>
/// Unpacks the encrypted Firefox backup into a new profile (Profiles\rekit.restored) and makes it Firefox's default.
/// Asks for the password the backup was made with; it's never stored. Runs last, so a password box waiting for an
/// answer never holds up the rest of the restore.
/// </summary>
public sealed class FirefoxRestoreStep : RestoreStep
{
    public const string StepId = "firefox:profile";
    public const int MaxTries = 3;

    public FirefoxRestoreStep() : base(StepId, "Restore your Firefox profile (logins, cookies, tabs)", Phases.Finish)
        => DependsOn.Add("winget:Mozilla.Firefox");

    public override bool RetryOnFailure => false;

    public override string Describe(RestoreContext ctx) =>
        $"Ask for the backup password, unpack {ctx.Manifest.Bundle?.Firefox?.Files ?? 0} file(s) into a new Firefox profile ({FirefoxProfiles.RestoredName}) and make it the default.";

    public override async Task<StepOutcome> RunAsync(RestoreContext ctx, CancellationToken ct)
    {
        var info = ctx.Manifest.Bundle?.Firefox;
        if (info is null) return StepOutcome.Skipped("The bundle has no Firefox backup.");
        var file = ctx.Bundle.Path(info.File);
        if (!ctx.Fs.FileExists(file)) return StepOutcome.Failed($"The Firefox backup {info.File} is missing from the bundle.");

        var ini = FirefoxProfiles.ProfilesIni(ctx.Sys);
        var iniText = ctx.Fs.FileExists(ini) ? ctx.Fs.ReadAllText(ini) : null;
        if (FirefoxProfiles.IsRegistered(iniText) && ctx.Fs.DirectoryExists(FirefoxProfiles.RestoredDir(ctx.Sys)))
            return StepOutcome.Skipped("Already restored.");

        var how = $"Rekit.com --firefox-restore --bundle \"{ctx.Bundle.Root}\"";
        if (ctx.AskSecret is null)
            return StepOutcome.NeedsUser($"Needs the Firefox backup password. Press Retry failed in the Rekit window, or run {how}.");

        if (ctx.Platform.IsProcessRunning("firefox.exe") && !await ctx.Platform.CloseProcessAsync("firefox.exe", TimeSpan.FromSeconds(20), ct))
            return StepOutcome.NeedsUser("Close Firefox, then press Retry failed.");

        var dest = FirefoxProfiles.RestoredDir(ctx.Sys);
        string? error = null;
        for (var attempt = 1; attempt <= MaxTries; attempt++)
        {
            var pw = ctx.AskSecret(new SecretRequest("Firefox backup password",
                $"Type the password you chose when the Firefox profile '{info.ProfileName}' was backed up.", Error: error));
            if (string.IsNullOrEmpty(pw))
                return StepOutcome.NeedsUser($"No password typed, so Firefox wasn't restored. Press Retry failed, or run {how}.");
            try
            {
                using var stream = ctx.Fs.OpenRead(file);
                using var dec = new DecryptingStream(stream, pw);
                var n = ProfileArchive.Extract(ctx.Fs, dec, dest, ct);
                Register(ctx, ini, iniText);
                return StepOutcome.Done($"Restored {n} file(s) into a new Firefox profile and made it the default. Open Firefox: you should still be signed in to most sites. If it opens empty, go to about:profiles and press 'Set as default profile' under {FirefoxProfiles.RestoredName}, then restart Firefox.");
            }
            catch (WrongPasswordException)
            {
                error = $"That password didn't open the backup (try {attempt} of {MaxTries}).";
                ctx.Log("Firefox backup: wrong password, try " + attempt);
            }
            catch (InvalidDataException ex)
            {
                return StepOutcome.Failed("The Firefox backup couldn't be read: " + ex.Message);
            }
        }
        return StepOutcome.NeedsUser($"The password was wrong {MaxTries} times. Press Retry failed to try again, or run {how}.");
    }

    private static void Register(RestoreContext ctx, string ini, string? iniText)
    {
        ctx.Fs.Backup(ini);
        ctx.Fs.WriteAllText(ini, FirefoxProfiles.Register(iniText));
        var installs = FirefoxProfiles.InstallsIni(ctx.Sys);
        if (ctx.Fs.FileExists(installs) && FirefoxProfiles.RegisterInstalls(ctx.Fs.ReadAllText(installs)) is { } updated)
        {
            ctx.Fs.Backup(installs);
            ctx.Fs.WriteAllText(installs, updated);
        }
    }
}
