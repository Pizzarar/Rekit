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

        var vdf = Path2(SteamDir(ctx), @"steamapps\libraryfolders.vdf");
        if (!ctx.Fs.FileExists(vdf))
            return StepOutcome.NeedsUser("Open Steam once and sign in (it creates its library list on first run), close it, then press Retry.");

        var root = Vdf.Parse(ctx.Fs.ReadAllText(vdf));
        var folders = root["libraryfolders"];
        if (folders is null || !folders.IsObject)
            return StepOutcome.NeedsUser("Steam's library list looks unusual, so Rekit left it alone. Add the drive in Steam: Settings > Storage > Add Drive.");
        if (folders.Children.Any(c => c.Value.IsObject && Same(c.Value.Str("path"), path)))
            return StepOutcome.Skipped("Steam already lists this library.");

        if (ctx.Platform.IsProcessRunning("steam.exe") && !await ctx.Platform.CloseProcessAsync("steam.exe", TimeSpan.FromSeconds(30), ct))
            return StepOutcome.NeedsUser("Close Steam completely (tray icon > Exit), then press Retry.");

        var next = folders.Children.Select(c => int.TryParse(c.Key, out var n) ? n : -1).DefaultIfEmpty(-1).Max() + 1;
        var entry = new VdfNode();
        entry.Children.Add(new("path", new VdfNode(path)));
        entry.Children.Add(new("label", new VdfNode("")));
        entry.Children.Add(new("contentid", new VdfNode(Random.Shared.NextInt64(1, long.MaxValue).ToString())));
        entry.Children.Add(new("totalsize", new VdfNode("0")));
        entry.Children.Add(new("apps", new VdfNode()));
        folders.Children.Add(new(next.ToString(), entry));

        ctx.Fs.Backup(vdf);
        ctx.Fs.WriteAllText(vdf, VdfWriter.Write(root));
        return StepOutcome.Done($"Added to Steam. Open Steam; it finds the {_lib.GameCount} installed game(s) there (it may verify some).");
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
