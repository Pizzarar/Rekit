using Rekit.Core.Abstractions;
using Rekit.Core.Models;
using Rekit.Core.Paths;
using Rekit.Core.Text;

namespace Rekit.Inventory.Scanners;

/// <summary>
/// Finds config folders worth carrying over (spec revision: recipe suggester). Scans AppData, LocalAppData,
/// %USERPROFILE%\.*, Documents\My Games and Saved Games, matches folder names to installed apps, and ranks by
/// size and last change. Read-only.
/// </summary>
public sealed class RecipeSuggester
{
    public const long TickSizeLimit = 200L * 1024 * 1024;
    public static readonly TimeSpan TickRecency = TimeSpan.FromDays(90);

    /// <summary>Excluded inside every suggestion: caches, logs, crash dumps, temp, and credential stores that won't decrypt after a reinstall.</summary>
    public static readonly string[] ExcludeGlobs =
    [
        "*Cache*", "GPUCache", "ShaderCache", "Crashpad", "CrashDumps", "Crash Reports", "logs", "log", "*.log", "temp", "tmp", "*.tmp", "*.dmp",
        "Cookies", "Cookies-journal", "Login Data", "Login Data-journal", "Local Storage", "Session Storage", "IndexedDB", "Service Worker", "blob_storage", "Network Persistent State",
        "cookies.sqlite*", "logins.json", "logins-backup.json", "key4.db", "key3.db", "webappsstore.sqlite*", "sessionstore*",
        "lock", "*.lock", "parent.lock", ".parentlock", "SkeletonUILock-*", "LOCK", "lockfile",
    ];

    private static readonly HashSet<string> SkipTop = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft", "Packages", "Temp", "Programs", "CrashDumps", "D3DSCache", "ConnectedDevicesPlatform", "PeerDistRepub", "Comms",
        "VirtualStore", "IsolatedStorage", "PlaceholderTileLogoFolder", "Publishers", "Application Data", "History", "Temporary Internet Files",
        "SquirrelTemp", "npm-cache", "pip", "NVIDIA", "AMD", "Intel", "Package Cache", "Downloaded Installations", "WindowsApps", "Sun", "Mozilla Maintenance Service", "Mozilla",
        ".cache", ".dotnet", ".nuget", ".templateengine", ".ms-ad", ".Microsoft", ".vscode-server", ".IdentityService", ".librarymanager",
    };

    private readonly IFileSystem _fs;
    private readonly ISystemInfo _sys;
    private readonly PathTokens _tokens;
    private readonly Func<DateTime> _now;

    public RecipeSuggester(IFileSystem fs, ISystemInfo sys, PathTokens tokens, Func<DateTime>? now = null)
    {
        _fs = fs;
        _sys = sys;
        _tokens = tokens;
        _now = now ?? (() => DateTime.UtcNow);
    }

    public const string ProgramFolderReason = "The app's program files live here; they are reinstalled, not copied";

    public static bool IsExcluded(string name) => ExcludeGlobs.Any(g => PathUtil.GlobMatch(name, g));

    private sealed record Candidate(string Path, string Root, bool IsFile, bool IsGame);

    public List<ConfigSuggestion> Scan(
        IReadOnlyList<AppEntry> apps,
        IReadOnlyCollection<string> gameNames,
        IReadOnlyList<(string RecipeId, string ExpandedPath)> recipePaths,
        CancellationToken ct)
    {
        var cands = new List<Candidate>();
        void AddDirs(string? root, string label, bool game)
        {
            if (root is null || !_fs.DirectoryExists(root)) return;
            foreach (var e in _fs.EnumerateEntries(root))
            {
                if (e.IsReparsePoint || SkipTop.Contains(e.Name)) continue;
                if (e.IsDirectory) cands.Add(new Candidate(e.FullPath, label, false, game));
            }
        }

        AddDirs(_sys.AppData, "AppData", false);
        AddDirs(_sys.LocalAppData, "LocalAppData", false);
        var docs = _sys.KnownFolder("Documents");
        if (docs is not null) AddDirs(PathUtil.Combine(docs, "My Games"), "MyGames", true);
        AddDirs(_sys.KnownFolder("SavedGames"), "SavedGames", true);
        if (_fs.DirectoryExists(_sys.UserProfile))
            foreach (var e in _fs.EnumerateEntries(_sys.UserProfile).Where(e => e.Name.StartsWith('.') && !e.IsReparsePoint && !SkipTop.Contains(e.Name)))
                cands.Add(new Candidate(e.FullPath, "UserProfileDot", !e.IsDirectory, false));

        var appIndex = apps
            .Where(a => a.Category is AppCategory.App or AppCategory.StoreApp or AppCategory.Portable)
            .Select(a => (App: a, Tokens: NameMatcher.Tokens(a.Name), Pub: NameMatcher.Tokens(a.Publisher)))
            .ToList();

        var result = new List<ConfigSuggestion>();
        var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var now = _now();
        foreach (var c in cands)
        {
            ct.ThrowIfCancellationRequested();
            var folderName = PathUtil.GetFileName(c.Path).TrimStart('.');
            var (appName, strength, reason) = c.IsGame
                ? (MatchGame(folderName, gameNames) ?? folderName, 0.9, "Game config folder")
                : MatchApp(folderName, appIndex, c.Path);

            long size, files, excluded;
            DateTime? modified;
            var excludes = new List<string>();
            if (c.IsFile)
            {
                var fe = _fs.GetEntry(c.Path);
                size = fe?.Length ?? 0;
                files = 1;
                excluded = 0;
                modified = fe?.LastWriteUtc;
            }
            else
            {
                var st = FsWalker.Measure(_fs, c.Path, IsExcluded, maxEntries: 200_000, ct: ct);
                size = st.Bytes;
                files = st.Files;
                excluded = st.ExcludedBytes;
                modified = st.LastWriteUtc;
                excludes.AddRange(st.ExcludedDirs.Select(d => PathUtil.GetFileName(d)).Distinct(StringComparer.OrdinalIgnoreCase).Take(20));
            }
            if (files == 0) continue;
            // Unmatched folders are noise unless they changed recently.
            var recent = modified is not null && now - modified.Value <= TickRecency;
            if (appName is null && !recent) continue;

            var s = new ConfigSuggestion
            {
                AppName = appName,
                Path = PathUtil.Normalize(c.Path),
                TokenPath = _tokens.Tokenize(c.Path),
                Root = c.Root,
                IsFile = c.IsFile,
                SizeBytes = size,
                ExcludedBytes = excluded,
                FileCount = files,
                LastModifiedUtc = modified,
                MatchReason = reason,
                Excludes = ExcludeGlobs.ToList(),
            };
            s.Score = Score(strength, size, modified, now);
            s.Include = appName is not null && size < TickSizeLimit && recent && reason != ProgramFolderReason;

            var cover = recipePaths.FirstOrDefault(r => PathUtil.IsUnder(r.ExpandedPath, s.Path) || PathUtil.IsUnder(s.Path, r.ExpandedPath));
            if (cover.RecipeId is not null)
            {
                s.CoveredByRecipe = cover.RecipeId;
                s.Include = false;
            }

            var baseId = "cfg-" + NameMatcher.Slug(appName ?? folderName);
            var id = baseId;
            for (var n = 2; !usedIds.Add(id); n++) id = $"{baseId}-{n}";
            s.Id = id;
            result.Add(s);
        }
        return result.OrderByDescending(r => r.Include).ThenByDescending(r => r.Score).ToList();
    }

    /// <summary>Higher for a strong name match, small size and a recent change.</summary>
    public static double Score(double matchStrength, long size, DateTime? modifiedUtc, DateTime nowUtc)
    {
        var ageDays = modifiedUtc is null ? 3650 : Math.Max(0, (nowUtc - modifiedUtc.Value).TotalDays);
        var recency = Math.Exp(-ageDays / 90.0);
        var mb = size / (1024.0 * 1024.0);
        var sizeScore = mb <= 0 ? 0 : mb < 200 ? 1.0 - (mb / 400.0) : 0.25 / Math.Log10(mb);
        return Math.Round(0.5 * matchStrength + 0.3 * recency + 0.2 * sizeScore, 3);
    }

    private static string? MatchGame(string folder, IReadOnlyCollection<string> games)
    {
        string? best = null;
        double bestScore = 0;
        foreach (var g in games)
        {
            var sc = NameMatcher.NameSimilarity(folder, g);
            if (sc > bestScore) { bestScore = sc; best = g; }
        }
        return bestScore >= 0.8 ? best : null;
    }

    private (string? App, double Strength, string Reason) MatchApp(string folder, List<(AppEntry App, string[] Tokens, string[] Pub)> index, string path)
    {
        var ft = NameMatcher.Tokens(folder);
        if (ft.Length == 0) return (null, 0, "");
        AppEntry? best = null;
        double bestScore = 0;
        var how = "";
        foreach (var (app, tokens, pub) in index)
        {
            var name = NameMatcher.NameSimilarity(folder, app.Name);
            // Folder "obs-studio" vs app "OBS Studio"; folder "Code" vs "Microsoft Visual Studio Code" (all folder tokens in the name).
            var cover = ft.All(t => t.Length >= 3) ? NameMatcher.Coverage(ft, tokens) * 0.85 : 0;
            var score = Math.Max(name, cover);
            var h = "Folder name matches the installed app";
            if (pub.Length > 0)
            {
                var p = NameMatcher.NameSimilarity(folder, app.Publisher);
                if (p >= 0.85 && p * 0.8 > score) { score = p * 0.8; h = "Folder name matches the publisher"; }
            }
            if (app.InstallLocation is not null && PathUtil.IsUnder(app.InstallLocation, path))
                return (app.Name, 0.3, ProgramFolderReason);
            if (score > bestScore) { bestScore = score; best = app; how = h; }
        }
        if (best is not null && bestScore >= 0.75) return (best.Name, bestScore, how);
        return (null, 0.2, "No installed app matched this name");
    }
}

/// <summary>Looks for installers in Downloads that match Tier D apps (spec §5, Tier D).</summary>
public static class DownloadsInstallerFinder
{
    private static readonly string[] Exts = [".exe", ".msi", ".msix", ".msixbundle", ".appx", ".zip"];

    public static void Attach(IFileSystem fs, string? downloads, IEnumerable<AppEntry> manualApps)
    {
        if (downloads is null || !fs.DirectoryExists(downloads)) return;
        var files = fs.EnumerateEntries(downloads)
            .Where(e => !e.IsDirectory && Exts.Any(x => e.Name.EndsWith(x, StringComparison.OrdinalIgnoreCase)))
            .Select(e => (e, Tokens: NameMatcher.Tokens(System.IO.Path.GetFileNameWithoutExtension(e.Name)
                .Replace('_', ' ').Replace('-', ' '))))
            .ToList();
        if (files.Count == 0) return;
        foreach (var app in manualApps)
        {
            var at = NameMatcher.Tokens(app.Name).Where(t => t.Length >= 3).Take(2).ToArray();
            if (at.Length == 0) continue;
            app.LocalInstallers = files
                .Where(f => at.All(t => f.Tokens.Any(ft => ft.StartsWith(t, StringComparison.Ordinal) || t.StartsWith(ft, StringComparison.Ordinal) && ft.Length >= 4)))
                .OrderByDescending(f => f.e.LastWriteUtc)
                .Take(3)
                .Select(f => f.e.FullPath)
                .ToList();
        }
    }
}
