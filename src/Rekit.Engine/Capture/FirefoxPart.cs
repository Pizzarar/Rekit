using Rekit.Core.Manifest;
using Rekit.Core.Secure;
using Rekit.Engine.Browsers;
using Rekit.Engine.Bundle;

namespace Rekit.Engine.Capture;

/// <summary>
/// The whole default Firefox profile (bookmarks, saved logins, cookies, open tabs, extensions) into one
/// password-encrypted file in the bundle. Firefox keeps its cookies and sessions in plain files tied to nothing on
/// the PC, so the profile works again on a new install. Chromium browsers and most apps lock theirs to the old
/// Windows install, so Rekit doesn't copy theirs at all.
/// </summary>
public sealed class FirefoxPart : IBundlePart
{
    public string Name => "Back up the Firefox profile (encrypted)";
    public bool Enabled(BundleContext ctx) => ctx.Options.FirefoxPassword is not null;

    public Task RunAsync(BundleContext ctx, CancellationToken ct)
    {
        var profile = FirefoxProfiles.Default(ctx.Fs, ctx.Sys);
        if (profile is null)
        {
            ctx.Problem("Firefox", "No Firefox profile on this PC, so there was nothing to back up.", "info");
            return Task.CompletedTask;
        }
        if (ctx.Platform.IsProcessRunning("firefox.exe"))
        {
            ctx.Problem("Firefox", $"Firefox is open, so its profile wasn't backed up (open files can't be copied whole). Close Firefox, then run: Rekit.com --firefox-backup --bundle \"{ctx.Bundle.Root}\"", "error");
            return Task.CompletedTask;
        }
        Backup(ctx, profile, ctx.Options.FirefoxPassword!, ct);
        return Task.CompletedTask;
    }

    public static void Backup(BundleContext ctx, FirefoxProfiles.Profile profile, string password, CancellationToken ct)
    {
        var dest = ctx.Bundle.FirefoxBackup;
        var partial = dest + ".partial";
        ctx.Log($"Packing Firefox profile '{profile.Name}' from {profile.Dir} into {ctx.Bundle.Relative(dest)} (encrypted).");
        ArchiveResult r;
        using (var file = ctx.Fs.Create(partial))
        using (var enc = new EncryptingStream(file, password, leaveOpen: true))
        {
            r = ProfileArchive.Write(ctx.Fs, profile.Dir, enc, ct);
            enc.Complete();
        }

        // Read it back with the same password before calling it done: proves the file and the password both work.
        int readBack;
        using (var file = ctx.Fs.OpenRead(partial))
        using (var dec = new DecryptingStream(file, password))
            readBack = ProfileArchive.Count(dec, ct);
        if (readBack != r.Files)
        {
            ctx.Fs.DeleteFile(partial);
            ctx.Problem("Firefox", $"The Firefox backup didn't read back whole ({readBack} of {r.Files} files), so it was thrown away. Run the build again.", "error");
            return;
        }

        if (ctx.Fs.FileExists(dest)) ctx.Fs.DeleteFile(dest);
        ctx.Fs.MoveFile(partial, dest);
        ctx.Info.Firefox = new BundledFirefox
        {
            File = ctx.Bundle.Relative(dest),
            ProfileName = profile.Name,
            Files = r.Files,
            Bytes = r.Bytes,
            Unreadable = r.Unreadable,
            CapturedAt = DateTime.UtcNow,
        };
        ctx.Log($"Firefox backup: {r.Files} files, {r.Bytes} bytes, read back OK.");
        if (r.Unreadable.Count > 0)
            ctx.Problem("Firefox", $"{r.Unreadable.Count} Firefox file(s) couldn't be read and were left out: {string.Join(", ", r.Unreadable.Take(5))}{(r.Unreadable.Count > 5 ? " ..." : "")}");
    }
}
