using Rekit.Core.Manifest;
using Rekit.Engine.Libraries;
using Rekit.Inventory.Parsing;

namespace Rekit.Engine.Restore.Steps;

/// <summary>Adds a Steam library that survived the reinstall (on another drive) back into Steam's libraryfolders.vdf.</summary>
public sealed class SteamLibraryStep : RestoreStep
{
    private readonly ManifestLibrary _lib;

    public SteamLibraryStep(ManifestLibrary lib) : base("library:steam:" + lib.Path.ToLowerInvariant(), $"Re-link Steam library {lib.Path}", Phases.Libraries)
    {
        _lib = lib;
        DependsOn.Add("winget:Valve.Steam");
    }

    public override bool RetryOnFailure => false;

    public override string Describe(RestoreContext ctx) => _lib.OnOsDrive
        ? "Was on the OS drive, so the games are gone; reinstall them from Steam."
        : $"Add {_lib.Path} ({_lib.GameCount} game(s)) to Steam's library list so Steam finds the installed games.";

    public static string SteamDir(RestoreContext ctx)
    {
        var reg = ctx.Reg.GetValue(RegHive.CurrentUser, RegView.Registry64, @"Software\Valve\Steam", "SteamPath") as string;
        if (!string.IsNullOrWhiteSpace(reg)) return reg.Replace('/', '\\');
        return Path2(ctx.Sys.ProgramFilesX86, "Steam");
    }

    public override async Task<StepOutcome> RunAsync(RestoreContext ctx, CancellationToken ct)
    {
        if (_lib.OnOsDrive)
            return StepOutcome.NeedsUser($"This Steam library was on the OS drive ({_lib.Path}), so a reinstall removed it. Reinstall the games from Steam.");
        var path = _lib.Path.TrimEnd('\\');
        if (!ctx.Fs.DirectoryExists(Path2(path, "steamapps")))
            return StepOutcome.NeedsUser($"Can't find {path}\\steamapps. If the drive letter changed, add the library in Steam: Settings > Storage > Add Drive.");

        var steamDir = SteamDir(ctx);
        var vdf = Path2(steamDir, @"steamapps\libraryfolders.vdf");
        var started = false;
        if (!ctx.Fs.FileExists(vdf))
        {
            // A fresh Steam writes its library list on its first start. Start it once (as you, not as admin), wait
            // for the file, then close it so the list can be edited.
            var exe = Path2(steamDir, "steam.exe");
            if (!ctx.Fs.FileExists(exe))
                return StepOutcome.NeedsUser("Steam isn't installed yet. Press Retry failed once it is.");
            ctx.Log("Starting Steam once so it sets itself up (it may update first).");
            started = ctx.Platform.StartDetached("explorer.exe", Quote(exe));
            for (var waited = TimeSpan.Zero; started && !ctx.Fs.FileExists(vdf) && waited < FirstRunWait; waited += Poll)
                await ctx.Delay(Poll, ct);
            if (!ctx.Fs.FileExists(vdf))
                return StepOutcome.NeedsUser("Open Steam once and sign in (it creates its library list on first run), close it, then press Retry.");
            await ShutdownSteam(ctx, exe, ct);
        }

        var root = Vdf.Parse(ctx.Fs.ReadAllText(vdf));
        var folders = root["libraryfolders"];
        if (folders is null || !folders.IsObject)
            return StepOutcome.NeedsUser("Steam's library list looks unusual, so Rekit left it alone. Add the drive in Steam: Settings > Storage > Add Drive.");
        if (folders.Children.Any(c => c.Value.IsObject && Same(c.Value.Str("path"), path)))
            return StepOutcome.Skipped("Steam already lists this library.");

        if (ctx.Platform.IsProcessRunning("steam.exe"))
        {
            await ShutdownSteam(ctx, Path2(steamDir, "steam.exe"), ct);
            if (ctx.Platform.IsProcessRunning("steam.exe"))
                return StepOutcome.NeedsUser("Close Steam completely (tray icon > Exit), then press Retry.");
        }

        // The library keeps its own id and label in <library>\libraryfolder.vdf; reuse them so Steam treats it as the same library.
        var (contentId, label) = LibraryIdentity(ctx, path);
        var next = folders.Children.Select(c => int.TryParse(c.Key, out var n) ? n : -1).DefaultIfEmpty(-1).Max() + 1;
        var entry = new VdfNode();
        entry.Children.Add(new("path", new VdfNode(path)));
        entry.Children.Add(new("label", new VdfNode(label)));
        entry.Children.Add(new("contentid", new VdfNode(contentId)));
        entry.Children.Add(new("totalsize", new VdfNode("0")));
        entry.Children.Add(new("apps", new VdfNode()));
        folders.Children.Add(new(next.ToString(), entry));

        ctx.Fs.Backup(vdf);
        ctx.Fs.WriteAllText(vdf, VdfWriter.Write(root));
        var manifests = ctx.Fs.EnumerateEntries(Path2(path, "steamapps")).Count(e => !e.IsDirectory && e.Name.StartsWith("appmanifest_", StringComparison.OrdinalIgnoreCase));
        if (started) ctx.Platform.StartDetached("explorer.exe", Quote(Path2(steamDir, "steam.exe")));
        return StepOutcome.Done($"Added to Steam with {manifests} installed game(s); Steam picks them up instead of downloading them (it may verify a few). {(started ? "Steam is open again for you to sign in." : "Open Steam and sign in.")}");
    }

    public static readonly TimeSpan FirstRunWait = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan Poll = TimeSpan.FromSeconds(5);

    private static string Quote(string p) => "\"" + p + "\"";

    /// <summary>"steam.exe -shutdown" asks a running Steam to exit cleanly; force it only if that doesn't work.</summary>
    private static async Task ShutdownSteam(RestoreContext ctx, string exe, CancellationToken ct)
    {
        if (!ctx.Platform.IsProcessRunning("steam.exe")) return;
        ctx.Platform.StartDetached(exe, "-shutdown");
        for (var i = 0; i < 12 && ctx.Platform.IsProcessRunning("steam.exe"); i++) await ctx.Delay(Poll, ct);
        if (ctx.Platform.IsProcessRunning("steam.exe")) await ctx.Platform.CloseProcessAsync("steam.exe", TimeSpan.FromSeconds(30), ct);
    }

    internal static (string ContentId, string Label) LibraryIdentity(RestoreContext ctx, string path)
    {
        var file = Path2(path, "libraryfolder.vdf");
        try
        {
            if (ctx.Fs.FileExists(file))
            {
                var node = Vdf.Parse(ctx.Fs.ReadAllText(file))["libraryfolder"];
                var id = node?.Str("contentid");
                if (!string.IsNullOrWhiteSpace(id) && long.TryParse(id, out _)) return (id, node?.Str("label") ?? "");
            }
        }
        catch (Exception ex) { ctx.Log("Couldn't read " + file + ": " + ex.Message); }
        return (Random.Shared.NextInt64(1, long.MaxValue).ToString(), "");
    }

    private static bool Same(string? a, string b) =>
        a is not null && string.Equals(a.Replace('/', '\\').TrimEnd('\\'), b, StringComparison.OrdinalIgnoreCase);

    private static string Path2(string a, string b) => a.TrimEnd('\\') + "\\" + b;
}

/// <summary>Launchers with no safe file to edit: tells the user the exact clicks, with the library path.</summary>
public sealed class LauncherGuideStep : RestoreStep
{
    private readonly ManifestLibrary _lib;

    public LauncherGuideStep(ManifestLibrary lib) : base($"library:{lib.Launcher}:{lib.Path.ToLowerInvariant()}", $"Re-link {Name(lib.Launcher)} games in {lib.Path}", Phases.Libraries)
        => _lib = lib;

    public override bool RetryOnFailure => false;

    public static string Name(string launcher) => launcher switch
    {
        "epic" => "Epic Games",
        "gog" => "GOG Galaxy",
        "ea" => "EA app",
        "battlenet" => "Battle.net",
        "ubisoft" => "Ubisoft Connect",
        "xbox" => "Xbox app",
        _ => launcher,
    };

    public static string Guide(string launcher, string path) => launcher switch
    {
        "epic" => $"In Epic Games Launcher, click Install on each game and choose {path} as the folder. Epic checks the files already there instead of downloading them again.",
        "gog" => $"In GOG Galaxy: Add games & friends > Add game > Scan and import folders, then pick {path}.",
        "ea" => "In the EA app, open each game in your library, use the ... menu > Locate game, and point it at its folder in " + path + ".",
        "battlenet" => $"In Battle.net, select each game and use 'Locate the game' under the Install button, pointing at its folder in {path}.",
        "ubisoft" => $"In Ubisoft Connect, open each game and choose 'Locate installed game', pointing at its folder in {path}.",
        "xbox" => $"The Xbox app usually downloads its games again. In the Xbox app: Settings > Install options, set the install drive to the one holding {path}; for each game, Install may find the existing files.",
        _ => $"Point the launcher at {path}.",
    };

    public override string Describe(RestoreContext ctx) => _lib.OnOsDrive
        ? "Was on the OS drive; reinstall these games."
        : Guide(_lib.Launcher, _lib.Path);

    public override Task<StepOutcome> RunAsync(RestoreContext ctx, CancellationToken ct)
    {
        if (_lib.OnOsDrive)
            return Task.FromResult(StepOutcome.NeedsUser($"These {Name(_lib.Launcher)} games were on the OS drive ({_lib.Path}), so they need reinstalling."));
        if (!ctx.Fs.DirectoryExists(_lib.Path))
            return Task.FromResult(StepOutcome.NeedsUser($"Can't find {_lib.Path}. If the drive letter changed, use the new letter. " + Guide(_lib.Launcher, _lib.Path)));
        return Task.FromResult(StepOutcome.NeedsUser(Guide(_lib.Launcher, _lib.Path)));
    }
}

/// <summary>
/// A user folder (Documents, Pictures ...) that already lived on another drive: point Windows back at it. The
/// files are still there; only the folder's location setting was lost. Logged so Revert can undo it.
/// </summary>
public sealed class KnownFolderStep : RestoreStep
{
    private readonly ManifestUserFolder _folder;

    public KnownFolderStep(ManifestUserFolder folder) : base("knownfolder:" + folder.Name.ToLowerInvariant(), $"Point {folder.Name} at {folder.Path}", Phases.UserFolders)
        => _folder = folder;

    public override bool RetryOnFailure => false;

    public static bool Applies(ManifestUserFolder f) => f.Action.StartsWith("Skip: not on the OS drive", StringComparison.OrdinalIgnoreCase);

    public override string Describe(RestoreContext ctx) => $"Set the {_folder.Name} folder's location to {_folder.Path} (files stay where they are).";

    public override Task<StepOutcome> RunAsync(RestoreContext ctx, CancellationToken ct)
    {
        if (!ctx.Fs.DirectoryExists(_folder.Path))
            return Task.FromResult(StepOutcome.NeedsUser($"Can't find {_folder.Path}. If the drive letter changed, right-click {_folder.Name} in File Explorer > Properties > Location and pick the folder."));
        var current = ctx.Sys.KnownFolder(_folder.Name);
        if (current is not null && string.Equals(current.TrimEnd('\\'), _folder.Path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(StepOutcome.Skipped("Already points there."));
        ctx.Platform.SetKnownFolder(_folder.Name, _folder.Path);
        ctx.Record(new Change { Type = ChangeType.KnownFolder, Step = Id, Name = _folder.Name, Old = current, New = _folder.Path });
        return Task.FromResult(StepOutcome.Done($"{_folder.Name} now opens {_folder.Path}."));
    }
}
