using Rekit.Core.Text;
using Rekit.Engine.Bundle;
using Rekit.Inventory.Scanners;

namespace Rekit.Engine.Capture;

/// <summary>
/// Lists what's yours on the OS drive that the bundle doesn't hold, so the checklist can say so before the wipe.
/// Rekit copies known folders and matched app settings; anything else (C:\dev, a source folder in the profile, SSH
/// keys, WSL) would otherwise disappear without a word.
/// </summary>
public sealed class NotCopiedPart : IBundlePart
{
    public string Name => "List what isn't in the bundle";
    public bool Enabled(BundleContext ctx) => true;

    private static readonly string[] ProfileNoise =
        ["AppData", "Contacts", "Favorites", "Links", "Searches", "3D Objects", "Saved Games", "OneDrive", "IntelGraphicsProfiles", "MicrosoftEdgeBackups"];

    /// <summary>Dot folders with keys or sign-ins that can't be made again.</summary>
    private static readonly string[] KeyFolders = [".ssh", ".gnupg", ".aws", ".azure", ".kube"];

    public Task RunAsync(BundleContext ctx, CancellationToken ct)
    {
        var list = ctx.Info.NotCopied;
        list.Clear();
        var os = ctx.Sys.OsDrive;
        var known = new List<string>();

        foreach (var u in ctx.Manifest.UserFolders)
        {
            var path = ctx.Sys.KnownFolder(u.Name) ?? ctx.Tokens.Expand(u.Path);
            known.Add(path);
            if (!PathUtil.IsOnDrive(path, os)) continue;
            if (u.Action.Contains("OneDrive", StringComparison.OrdinalIgnoreCase) && !u.Include)
                list.Add($"{u.Name} ({path}): left to OneDrive. Check OneDrive is signed in and says \"Your files are synced\"; anything not uploaded is lost.");
            else if (!u.Include || !ctx.Options.CopyUserFolders)
                Add(path, u.Name + " isn't ticked");
        }
        foreach (var s in ctx.Manifest.SkipPaths)
            list.Add($"{ctx.Tokens.Expand(s)}: left out on the Big files tab.");

        // Paths the bundle already covers, or that have their own checklist line.
        var covered = known
            .Concat(ctx.Info.Portable.Select(p => ctx.Tokens.Expand(p.Path)))
            .Concat(ctx.Manifest.Libraries.Select(l => ctx.Tokens.Expand(l.Path)))
            .Concat(ctx.Manifest.Recipes.Select(ctx.Recipe).Where(r => r is not null).SelectMany(r => r!.Capture.Files).Select(f => ctx.Tokens.Expand(f.Path)))
            .Append(ctx.Bundle.Root)
            .ToList();
        bool Covered(string p) => covered.Any(c => PathUtil.IsUnder(p, c));
        string Why(string p) => covered.Any(c => PathUtil.IsUnder(c, p)) ? "only partly copied" : "not copied";

        foreach (var e in ctx.Fs.EnumerateEntries(ctx.Sys.UserProfile).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (!e.IsDirectory || e.IsReparsePoint || Covered(e.FullPath) || ProfileNoise.Contains(e.Name, StringComparer.OrdinalIgnoreCase)) continue;
            if (e.Name.StartsWith('.') && !KeyFolders.Contains(e.Name, StringComparer.OrdinalIgnoreCase)) continue;
            Add(e.FullPath, e.Name.StartsWith('.') ? "keys or sign-ins, " + Why(e.FullPath) : Why(e.FullPath));
        }
        foreach (var e in ctx.Fs.EnumerateEntries(os + "\\").OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (!e.IsDirectory || e.IsReparsePoint || e.Name.StartsWith('$') || BigItemScanner.SystemRootFolders.Contains(e.Name) || Covered(e.FullPath)) continue;
            Add(e.FullPath, Why(e.FullPath));
        }

        // Game saves: only recently changed folders that match an app are ticked, and LocalLow isn't looked at.
        var saved = ctx.Sys.KnownFolder("SavedGames");
        if (saved is not null && PathUtil.IsOnDrive(saved, os))
            foreach (var e in ctx.Fs.EnumerateEntries(saved).Where(e => e.IsDirectory && !e.IsReparsePoint && !Covered(e.FullPath)))
                Add(e.FullPath, "game saves, not ticked");
        Add(PathUtil.Combine(PathUtil.GetParent(ctx.Sys.LocalAppData) ?? "", "LocalLow"), "not copied; many Unity games keep saves here. Check yours have cloud saves");

        if (ctx.Reg.GetSubKeyNames(RegHive.CurrentUser, RegView.Registry64, @"Software\Microsoft\Windows\CurrentVersion\Lxss").Any(k => k.StartsWith('{')))
            list.Add("WSL: your Linux distributions aren't copied. Export each one: wsl --export <name> <file on another drive>.");
        return Task.CompletedTask;

        void Add(string path, string why)
        {
            if (!ctx.Fs.DirectoryExists(path)) return;
            var st = FsWalker.Measure(ctx.Fs, path, maxEntries: 200_000, ct: ct);
            if (st.Files == 0) return;
            list.Add($"{path} ({(st.Truncated ? "over " : "")}{Format.Bytes(st.Bytes)}, {st.Files:N0} files): {why}.");
        }
    }
}
