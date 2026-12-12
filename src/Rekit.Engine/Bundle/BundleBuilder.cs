using Rekit.Core.Manifest;
using Rekit.Core.Paths;

namespace Rekit.Engine.Bundle;

/// <summary>
/// Spec §4 "Bundle build": runs after the scan has written manifest.json. Each part adds its files and records
/// them in manifest.Bundle; one part failing never stops the others.
/// </summary>
public static class BundleBuilder
{
    public static async Task BuildAsync(BundleContext ctx, IEnumerable<IBundlePart> parts, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var info = ctx.Info;
        info.BuiltAt = DateTime.UtcNow;
        info.ToolVersion = ctx.Manifest.ToolVersion;
        info.Problems.Clear();
        CheckDrive(ctx);

        foreach (var part in parts)
        {
            ct.ThrowIfCancellationRequested();
            if (!part.Enabled(ctx)) continue;
            progress?.Report(part.Name);
            ctx.Log("== " + part.Name);
            try { await part.RunAsync(ctx, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { ctx.Problem(part.Name, "Failed: " + ex.Message, "error"); }
        }

        ctx.Fs.WriteAllText(ctx.Bundle.Manifest, ManifestSerializer.Serialize(ctx.Manifest));
    }

    private static void CheckDrive(BundleContext ctx)
    {
        var drive = PathUtil.DriveOf(ctx.Bundle.Root);
        if (drive is null) return;
        if (PathUtil.IsOnDrive(ctx.Bundle.Root, ctx.Sys.OsDrive))
            ctx.Problem("Bundle", $"The bundle is on the OS drive ({ctx.Sys.OsDrive}). Windows setup will erase it; move it to another drive before reinstalling.", "error");
        var d = ctx.Sys.GetDrives().FirstOrDefault(x => PathUtil.IsOnDrive(ctx.Bundle.Root, x.Name));
        if (d?.Format?.Equals("FAT32", StringComparison.OrdinalIgnoreCase) == true)
            ctx.Problem("Bundle", "The bundle drive is FAT32, which can't hold files over 4 GB. Large installers or user files will fail to copy; exFAT or NTFS avoids that.");
    }

    /// <summary>The standard parts, in build order.</summary>
    public static List<IBundlePart> DefaultParts() =>
    [
        new CopySelfPart(),
        new Capture.OsDiskPart(),
        new Capture.InstallersPart(),
        new Capture.PortablePart(),
        new Capture.ConfigsPart(),
        new Capture.UserFoldersPart(),
        new Capture.SettingsPart(),
        new Capture.NvidiaPart(),
        new Capture.DriversPart(),
        new Capture.AutounattendPart(),
        new Capture.ChecklistPart(),
        new Capture.IndexPart(),
    ];
}

/// <summary>Puts Rekit.exe in the bundle root so restore needs nothing but the bundle.</summary>
public sealed class CopySelfPart : IBundlePart
{
    public string Name => "Copy Rekit.exe into the bundle";
    public bool Enabled(BundleContext ctx) => ctx.Options.SelfExe is not null;

    public Task RunAsync(BundleContext ctx, CancellationToken ct)
    {
        var self = ctx.Options.SelfExe!;
        if (PathUtil.Normalize(self).Equals(ctx.Bundle.Exe, StringComparison.OrdinalIgnoreCase)) return Task.CompletedTask;
        ctx.Fs.EnsureParent(ctx.Bundle.Exe);
        ctx.Fs.CopyFile(self, ctx.Bundle.Exe, overwrite: true);
        return Task.CompletedTask;
    }
}
