using Rekit.Core.Manifest;
using Rekit.Engine.Bundle;
using Rekit.Engine.Tools;

namespace Rekit.Engine.Capture;

/// <summary>Tier E: copies portable app folders on the OS drive into portable\&lt;id&gt;. Folders on other drives survive the wipe and are left where they are.</summary>
public sealed class PortablePart : IBundlePart
{
    public string Name => "Copy portable apps";
    public bool Enabled(BundleContext ctx) => ctx.Options.CopyPortable;

    public async Task RunAsync(BundleContext ctx, CancellationToken ct)
    {
        ctx.Info.Portable.Clear();
        foreach (var app in ctx.Manifest.Apps.Where(a => a.Source == "portable" && a.Path is not null))
        {
            var src = app.Path!;
            if (!ctx.Fs.DirectoryExists(src))
            {
                ctx.Problem("Portable", $"{app.Name}: {src} isn't there any more.");
                continue;
            }
            var stats = FsWalker.Measure(ctx.Fs, src);
            var entry = new BundledPortable { AppId = app.Id, Name = app.Name, Path = ctx.Tokens.Tokenize(src), Files = stats.Files, Bytes = stats.Bytes };
            if (!PathUtil.IsOnDrive(src, ctx.Sys.OsDrive))
            {
                ctx.Info.Portable.Add(entry); // kept in place
                continue;
            }
            var dest = ctx.Bundle.Portable(app.Id);
            var r = await Robocopy.RunAsync(ctx.Proc, src, dest, PathUtil.Combine(ctx.Bundle.Logs, "robocopy-portable.log"), false, null, null, ct);
            if (!r.Success)
            {
                ctx.Problem("Portable", $"{app.Name}: {r.Summary}. {r.Error}", "error");
                continue;
            }
            entry.BundleDir = ctx.Bundle.Relative(dest);
            ctx.Info.Portable.Add(entry);
        }
    }
}
