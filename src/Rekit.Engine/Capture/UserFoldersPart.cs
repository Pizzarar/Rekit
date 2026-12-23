using Rekit.Core.Manifest;
using Rekit.Engine.Bundle;
using Rekit.Engine.Tools;

namespace Rekit.Engine.Capture;

/// <summary>Copies the ticked user folders into userdata\&lt;name&gt; with robocopy, then checks the file count matches.</summary>
public sealed class UserFoldersPart : IBundlePart
{
    public string Name => "Copy user folders";
    public bool Enabled(BundleContext ctx) => ctx.Options.CopyUserFolders;

    public async Task RunAsync(BundleContext ctx, CancellationToken ct)
    {
        ctx.Info.UserData.Clear();
        foreach (var u in ctx.Manifest.UserFolders.Where(u => u.Include))
        {
            var src = ctx.Sys.KnownFolder(u.Name) ?? ctx.Tokens.Expand(u.Path);
            if (!ctx.Fs.DirectoryExists(src)) continue;
            var dest = ctx.Bundle.UserData(u.Name);
            ctx.Log($"Copying {src} ({u.FileCount} files)");
            var skip = SkipUnder(ctx, src);
            var skipDirs = skip.Where(ctx.Fs.DirectoryExists).ToList();
            var skipFiles = skip.Where(ctx.Fs.FileExists).ToList();
            if (skip.Count > 0) ctx.Log($"Leaving out {skip.Count} item(s) unticked on the cleanup view");
            var r = await Robocopy.RunAsync(ctx.Proc, src, dest, PathUtil.Combine(ctx.Bundle.Logs, "robocopy-userdata.log"), false, skipDirs, skipFiles, ct);
            if (!r.Success)
            {
                // One locked file makes robocopy report failure although everything else was copied. Keep the folder
                // in the bundle, marked incomplete, so restore still brings back what's there.
                var got = ctx.Fs.DirectoryExists(dest) ? FsWalker.Measure(ctx.Fs, dest, ct: ct) : null;
                ctx.Problem("User folders", $"{u.Name}: {r.Summary} ({got?.Files ?? 0} files are in the bundle). Look for ERROR lines in logs\\robocopy-userdata.log, close whatever has those files open and build again. {r.Error}".Trim(), "error");
                if (got is { Files: > 0 })
                    ctx.Info.UserData.Add(new BundledUserFolder { Name = u.Name, Dir = ctx.Bundle.Relative(dest), Files = got.Files, Bytes = got.Bytes, Verified = false });
                continue;
            }
            var a = FsWalker.Measure(ctx.Fs, src);
            var skipped = skipFiles.Count + skipDirs.Sum(d => FsWalker.Measure(ctx.Fs, d).Files);
            var b = FsWalker.Measure(ctx.Fs, dest);
            var ok = b.Files >= a.Files - skipped;
            if (!ok) ctx.Problem("User folders", $"{u.Name}: the copy has {b.Files} files but the source has {a.Files - skipped} to copy. Check logs\\robocopy-userdata.log before you wipe.", "error");
            ctx.Info.UserData.Add(new BundledUserFolder { Name = u.Name, Dir = ctx.Bundle.Relative(dest), Files = b.Files, Bytes = b.Bytes, Verified = ok });
        }
    }

    /// <summary>Skip paths from the cleanup view that sit inside <paramref name="root"/>, expanded for this machine.</summary>
    public static List<string> SkipUnder(BundleContext ctx, string root) =>
        ctx.Manifest.SkipPaths.Select(ctx.Tokens.Expand).Where(p => PathUtil.IsUnder(p, root) && !PathUtil.IsUnder(root, p)).ToList();
}
