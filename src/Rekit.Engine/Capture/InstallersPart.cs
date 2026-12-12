using Rekit.Core.Manifest;
using Rekit.Engine.Bundle;

namespace Rekit.Engine.Capture;

/// <summary>
/// Tier C: downloads each recipe's vendor installer into installers\&lt;recipe&gt; and checks it against the
/// recipe's SHA-256 (spec §12). A mismatch deletes the file and the app falls back to the manual list.
/// Tier D: installers for unmatched apps that are still sitting in Downloads are copied too, within a size budget.
/// </summary>
public sealed class InstallersPart : IBundlePart
{
    public string Name => "Download recipe installers";
    public bool Enabled(BundleContext ctx) => ctx.Options.DownloadInstallers;

    public async Task RunAsync(BundleContext ctx, CancellationToken ct)
    {
        ctx.Info.Installers.Clear();
        foreach (var app in ctx.Manifest.Apps.Where(a => a.Source == "recipe"))
        {
            var recipe = (app.Recipes ?? []).Select(ctx.Recipe).FirstOrDefault(r => r?.Installer is not null);
            if (recipe?.Installer is not { } inst)
            {
                ctx.Problem("Installers", $"{app.Name}: no recipe with an installer, so it's on the manual list.");
                continue;
            }
            var dir = ctx.Bundle.Installers(recipe.Id);
            var file = PathUtil.Combine(dir, InstallerDetect.FileNameFromUrl(inst.Url));
            var want = inst.Sha256.ToLowerInvariant();
            try
            {
                if (!ctx.Fs.FileExists(file) || ctx.Fs.Sha256(file) != want)
                {
                    ctx.Log($"Downloading {inst.Url}");
                    await ctx.Platform.DownloadAsync(inst.Url, file, ct);
                }
                var got = ctx.Fs.Sha256(file);
                if (got != want)
                {
                    ctx.Fs.DeleteFile(file);
                    ctx.Problem("Installers", $"{app.Name}: the download's SHA-256 ({got[..12]}…) doesn't match the recipe ({want[..12]}…). Deleted it; the vendor may have published a new version, so update the recipe's hash.", "error");
                    continue;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                ctx.Problem("Installers", $"{app.Name}: download failed ({ex.Message}).", "error");
                continue;
            }
            ctx.Info.Installers.Add(new BundledInstaller
            {
                AppId = app.Id, Name = app.Name, RecipeId = recipe.Id, File = ctx.Bundle.Relative(file), Sha256 = want,
                Args = inst.Args, Scope = inst.Scope, Source = "url", DetectName = recipe.Match.DisplayName ?? app.Name + "*",
            });
        }
        CopyManual(ctx);
    }

    private static void CopyManual(BundleContext ctx)
    {
        ctx.Info.ManualInstallers.Clear();
        var downloads = ctx.Sys.KnownFolder("Downloads");
        if (downloads is null || !ctx.Fs.DirectoryExists(downloads)) return;
        var files = ctx.Fs.EnumerateEntries(downloads)
            .Where(e => !e.IsDirectory && (e.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || e.Name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)))
            .ToList();
        long budget = ctx.Options.ManualInstallerBudget;
        foreach (var app in ctx.Manifest.Apps.Where(a => a.Source == "manual"))
        {
            var words = Words(app.Name);
            if (words.Count == 0) continue;
            var hits = files.Where(f => words.Any(w => f.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(f => f.LastWriteUtc).Take(1).ToList();
            if (hits.Count == 0 || hits[0].Length > budget) continue;
            var hit = hits[0];
            var dest = PathUtil.Combine(ctx.Bundle.ManualInstallers, hit.Name);
            if (!ctx.Fs.FileExists(dest)) ctx.Fs.CopyFile(hit.FullPath, dest, overwrite: false);
            budget -= hit.Length;
            ctx.Info.ManualInstallers.Add(ctx.Bundle.Relative(dest));
            files.Remove(hit);
        }
    }

    private static readonly HashSet<string> Noise = new(StringComparer.OrdinalIgnoreCase) { "microsoft", "windows", "software", "setup", "edition", "version", "update", "driver", "x64", "64-bit", "tools" };

    /// <summary>Distinctive words of an app name ("Elgato Stream Deck" → Elgato, Stream, Deck), 4+ letters.</summary>
    public static List<string> Words(string name) =>
        name.Split([' ', '-', '_', '.', '(', ')'], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length >= 4 && w.Any(char.IsLetter) && !Noise.Contains(w)).Take(2).ToList();
}
