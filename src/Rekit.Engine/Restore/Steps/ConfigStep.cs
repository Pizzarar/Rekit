using System.Text;
using Rekit.Core.Manifest;
using Rekit.Engine.Capture;
using Rekit.Engine.Tools;

namespace Rekit.Engine.Restore.Steps;

/// <summary>
/// Spec §6 restore: close the app, back up what's there (.rekit-bak), copy the captured files with old paths
/// rewritten to the new ones, import registry exports (after exporting the current key as a backup), then run
/// the recipe's restore commands (e.g. reinstall VS Code extensions).
/// </summary>
public sealed class ConfigStep : RestoreStep
{
    private readonly BundledConfig _c;

    public ConfigStep(BundledConfig c) : base("config:" + c.RecipeId, "Restore " + c.Name + " settings", Phases.Configs) => _c = c;

    private ConfigCapture Load(RestoreContext ctx) => ConfigCapture.Load(ctx.Fs.ReadAllText(PathUtil.Combine(ctx.Bundle.Path(_c.Dir), "capture.json")));

    public override string Describe(RestoreContext ctx)
    {
        var cap = Load(ctx);
        var parts = new List<string>();
        if (cap.Restore.RequiresAppClosed.Count > 0) parts.Add("close " + string.Join(", ", cap.Restore.RequiresAppClosed));
        parts.AddRange(cap.Files.Select(f => $"copy {f.Files} file(s) to {ctx.Expand(f.Path)}"));
        parts.AddRange(cap.Registry.Select(r => $"import {r.Key}"));
        parts.AddRange(cap.Restore.Commands.Select(c => "run " + c.Run));
        return string.Join("; ", parts) + ". Anything replaced is kept as .rekit-bak.";
    }

    public override async Task<StepOutcome> RunAsync(RestoreContext ctx, CancellationToken ct)
    {
        var dir = ctx.Bundle.Path(_c.Dir);
        if (!ctx.Fs.FileExists(PathUtil.Combine(dir, "capture.json"))) return StepOutcome.Failed("capture.json is missing from " + _c.Dir);
        var cap = Load(ctx);
        var problems = new List<string>();

        foreach (var exe in cap.Restore.RequiresAppClosed.Where(ctx.Platform.IsProcessRunning))
            if (!await ctx.Platform.CloseProcessAsync(exe, TimeSpan.FromSeconds(15), ct))
                return StepOutcome.Failed($"{exe} wouldn't close. Close it and press Retry failed.");

        int files = 0, backups = 0, rewritten = 0;
        foreach (var item in cap.Files)
        {
            var target = ctx.Expand(item.Path);
            var stored = PathUtil.Combine(dir, item.Stored);
            IEnumerable<(string Full, string Rel)> list = item.IsDirectory
                ? TreeCopy.Files(ctx.Fs, stored, []).ToList()
                : [(stored, "")];
            foreach (var (full, rel) in list)
            {
                var dest = rel == "" ? target : PathUtil.Combine(target, rel);
                var data = ctx.Fs.ReadAllBytes(full);
                if (cap.Restore.PathRewrite && PathRewriter.IsTextFile(dest, data))
                {
                    var text = Decode(data, out var enc);
                    var re = ctx.Rewriter.Rewrite(text);
                    if (re != text) { data = Encode(re, enc); rewritten++; }
                }
                if (ctx.Fs.FileExists(dest))
                {
                    if (ctx.Fs.ReadAllBytes(dest).AsSpan().SequenceEqual(data)) { files++; continue; }
                    ctx.Fs.Backup(dest);
                    backups++;
                }
                ctx.Fs.EnsureParent(dest);
                ctx.Fs.WriteAllBytes(dest, data);
                files++;
            }
        }

        var backupDir = PathUtil.Combine(ctx.Bundle.RestoreDir, @"backup\" + Bundle.BundleLayout.Safe(cap.RecipeId));
        var n = 0;
        foreach (var reg in cap.Registry)
        {
            var src = PathUtil.Combine(dir, reg.Stored);
            var bak = PathUtil.Combine(backupDir, $"{++n}-before.reg");
            ctx.Fs.EnsureParent(bak);
            await ctx.Proc.RunAsync("reg.exe", ["export", reg.Key, bak, "/y"], TimeSpan.FromMinutes(2), ct); // fails harmlessly if the key isn't there yet
            var import = src;
            if (cap.Restore.PathRewrite)
            {
                var text = Decode(ctx.Fs.ReadAllBytes(src), out _);
                var re = ctx.Rewriter.Rewrite(text);
                if (re != text)
                {
                    import = PathUtil.Combine(backupDir, $"{n}-rewritten.reg");
                    ctx.Fs.WriteAllBytes(import, Encode(re, Encoding.Unicode)); // .reg files are UTF-16
                }
            }
            var r = await ctx.Proc.RunAsync("reg.exe", ["import", import], TimeSpan.FromMinutes(2), ct);
            if (!r.Started || r.ExitCode != 0) problems.Add($"importing {reg.Key} failed");
        }

        if (cap.Restore.Commands.Count > 0)
        {
            ctx.Platform.RefreshPath(); // CLIs installed a minute ago (code, git) aren't on this process's PATH yet
            foreach (var c in cap.Restore.Commands)
            {
                if (c.Run.Contains("{line}"))
                {
                    var output = cap.Outputs.FirstOrDefault(o => c.Output is null || o.Stored.EndsWith(c.Output, StringComparison.OrdinalIgnoreCase));
                    if (output is null) { problems.Add($"no captured list for \"{c.Run}\""); continue; }
                    var lines = ctx.Fs.ReadAllText(PathUtil.Combine(dir, output.Stored)).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.Contains('"') && !l.Contains('&') && !l.Contains('|')).ToList();
                    var failed = 0;
                    foreach (var line in lines)
                    {
                        var r = await ctx.Proc.RunAsync("cmd.exe", ["/d", "/c", c.Run.Replace("{line}", line)], TimeSpan.FromMinutes(5), ct);
                        if (!r.Started || r.ExitCode != 0) failed++;
                    }
                    if (failed > 0) problems.Add($"{failed} of {lines.Count} \"{c.Run}\" runs failed");
                }
                else
                {
                    var r = await ctx.Proc.RunAsync("cmd.exe", ["/d", "/c", c.Run], TimeSpan.FromMinutes(10), ct);
                    if (!r.Started || r.ExitCode != 0) problems.Add($"\"{c.Run}\" failed");
                }
            }
        }

        var msg = $"{files} file(s) in place" + (backups > 0 ? $", {backups} older one(s) kept as .rekit-bak" : "") + (rewritten > 0 ? $", paths updated in {rewritten}" : "") +
                  (cap.Registry.Count > 0 ? $", {cap.Registry.Count} registry export(s) imported" : "") + ".";
        return problems.Count == 0 ? StepOutcome.Done(msg) : StepOutcome.Failed(msg + " But " + string.Join("; ", problems) + ".");
    }

    private static string Decode(byte[] data, out Encoding enc)
    {
        if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE) { enc = Encoding.Unicode; return Encoding.Unicode.GetString(data, 2, data.Length - 2); }
        if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF) { enc = new UTF8Encoding(true); return Encoding.UTF8.GetString(data, 3, data.Length - 3); }
        enc = new UTF8Encoding(false);
        return Encoding.UTF8.GetString(data);
    }

    private static byte[] Encode(string text, Encoding enc) => [.. enc.GetPreamble(), .. enc.GetBytes(text)];
}
