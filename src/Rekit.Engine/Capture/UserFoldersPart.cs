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
            var r = await Robocopy.RunAsync(ctx.Proc, src, dest, PathUtil.Combine(ctx.Bundle.Logs, "robocopy-userdata.log"), false, null, null, ct);
            if (!r.Success)
            {
                ctx.Problem("User folders", $"{u.Name}: {r.Summary}. {r.Error}", "error");
                continue;
            }
            var a = FsWalker.Measure(ctx.Fs, src);
            var b = FsWalker.Measure(ctx.Fs, dest);
            var ok = b.Files >= a.Files;
            if (!ok) ctx.Problem("User folders", $"{u.Name}: the copy has {b.Files} files but the source has {a.Files}. Check logs\\robocopy-userdata.log before you wipe.", "error");
            ctx.Info.UserData.Add(new BundledUserFolder { Name = u.Name, Dir = ctx.Bundle.Relative(dest), Files = b.Files, Bytes = b.Bytes, Verified = ok });
        }
    }
}
