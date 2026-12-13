using Rekit.Core.Manifest;
using Rekit.Engine.Bundle;
using Rekit.Engine.Tools;
using Rekit.Recipes;

namespace Rekit.Engine.Capture;

/// <summary>
/// Spec §6: for each recipe in the manifest, copies its files, exports its registry keys and saves its command
/// outputs into configs\&lt;recipe&gt;. Skips a recipe whose app is running (a live app can hold files half-written).
/// </summary>
public sealed class ConfigsPart : IBundlePart
{
    public string Name => "Capture app configs";
    public bool Enabled(BundleContext ctx) => ctx.Options.CaptureConfigs;

    public async Task RunAsync(BundleContext ctx, CancellationToken ct)
    {
        ctx.Info.Configs.Clear();
        foreach (var id in ctx.Manifest.Recipes)
        {
            ct.ThrowIfCancellationRequested();
            var recipe = ctx.Recipe(id);
            if (recipe is null)
            {
                ctx.Problem("Configs", $"Recipe {id} is listed in the manifest but wasn't found.");
                continue;
            }
            if (recipe.Capture.Files.Count == 0 && recipe.Capture.Registry.Count == 0 && recipe.Capture.Commands.Count == 0) continue;
            ctx.Info.Configs.Add(await CaptureOne(ctx, recipe, ct));
        }
    }

    public static async Task<BundledConfig> CaptureOne(BundleContext ctx, Recipe recipe, CancellationToken ct)
    {
        var name = recipe.Name ?? recipe.Id;
        var dir = ctx.Bundle.Config(recipe.Id);
        var result = new BundledConfig { RecipeId = recipe.Id, Name = name, Dir = ctx.Bundle.Relative(dir) };
        var running = recipe.Restore.RequiresAppClosed.FirstOrDefault(ctx.Platform.IsProcessRunning);
        if (running is not null)
        {
            result.Skipped = $"{running} was running. Close it and build again to capture {name}'s settings.";
            ctx.Problem("Configs", result.Skipped);
            return result;
        }

        var cap = new ConfigCapture { RecipeId = recipe.Id, Name = name, CapturedAt = DateTime.UtcNow, Restore = recipe.Restore, Exclude = recipe.Exclude };
        foreach (var f in recipe.Capture.Files)
        {
            var tokenPath = ctx.Tokens.Tokenize(ctx.Tokens.Expand(f.Path)); // normalise to this machine's tokens
            var src = ctx.Tokens.Expand(f.Path);
            var stored = PathUtil.Combine("files", TreeCopy.TokenDir(tokenPath));
            if (ctx.Fs.FileExists(src))
            {
                ctx.Fs.CopyFile(src, PathUtil.Combine(dir, stored), overwrite: true);
                cap.Files.Add(new ConfigItem { Path = tokenPath, Stored = stored, Files = 1 });
            }
            else if (ctx.Fs.DirectoryExists(src))
            {
                var n = 0;
                var skip = UserFoldersPart.SkipUnder(ctx, src);
                foreach (var (full, rel) in TreeCopy.Files(ctx.Fs, src, recipe.Exclude))
                {
                    if (skip.Any(sp => PathUtil.IsUnder(full, sp))) continue;
                    ctx.Fs.CopyFile(full, PathUtil.Combine(PathUtil.Combine(dir, stored), rel), overwrite: true);
                    n++;
                }
                cap.Files.Add(new ConfigItem { Path = tokenPath, Stored = stored, IsDirectory = true, Files = n });
            }
            else if (!f.Optional)
            {
                ctx.Problem("Configs", $"{name}: {f.Path} wasn't found.");
            }
        }

        var i = 0;
        foreach (var key in recipe.Capture.Registry)
        {
            var stored = $@"reg\{++i}.reg";
            var target = PathUtil.Combine(dir, stored);
            ctx.Fs.EnsureParent(target);
            var r = await ctx.Proc.RunAsync("reg.exe", ["export", key, target, "/y"], TimeSpan.FromMinutes(2), ct);
            if (r.Started && r.ExitCode == 0) cap.Registry.Add(new ConfigReg { Key = key, Stored = stored });
            else ctx.Problem("Configs", $"{name}: couldn't export {key} (it may not exist).");
        }

        foreach (var c in recipe.Capture.Commands)
        {
            var stored = @"out\" + (c.Output ?? $"command{cap.Outputs.Count + 1}.txt");
            var r = await ctx.Proc.RunAsync("cmd.exe", ["/d", "/c", c.Run], TimeSpan.FromMinutes(5), ct);
            if (r.Started && r.ExitCode == 0)
            {
                ctx.Fs.WriteAllText(PathUtil.Combine(dir, stored), r.StdOut);
                cap.Outputs.Add(new ConfigOutput { Command = c.Run, Stored = stored });
            }
            else ctx.Problem("Configs", $"{name}: \"{c.Run}\" failed{(r.Started ? $" (exit {r.ExitCode})" : "")}.");
        }

        result.Items = cap.Files.Count + cap.Registry.Count + cap.Outputs.Count;
        if (result.Items == 0) result.Skipped = "Nothing found to capture.";
        ctx.Fs.WriteAllText(PathUtil.Combine(dir, "capture.json"), cap.Serialize());
        return result;
    }
}
