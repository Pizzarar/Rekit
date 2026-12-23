using Rekit.Core.Abstractions;
using Rekit.Core.Manifest;
using Rekit.Core.Models;
using Rekit.Core.Paths;
using Rekit.Core.Text;
using Rekit.Inventory.Matching;
using Rekit.Inventory.Scanners;
using Rekit.Recipes;

namespace Rekit.Inventory;

public sealed class ScanOptions
{
    /// <summary>Where winget's export file is written during the scan. Must not be inside a folder being scanned.</summary>
    public string WorkDir { get; set; } = "";
    public List<string> PortableFolders { get; set; } = new();
    /// <summary>User recipe folders (YAML), e.g. &lt;bundle&gt;\recipes.</summary>
    public List<string> RecipeFolders { get; set; } = new();
    public string? SavedMatchesFile { get; set; }
    public bool UseWingetSearch { get; set; } = true;
    public int MaxWingetSearches { get; set; } = 150;
    public bool MeasureUserFolders { get; set; } = true;
    public bool IncludeDownloads { get; set; }
    public bool ScanStore { get; set; } = true;
    public bool ScanDrivers { get; set; } = true;
    public bool SuggestConfigs { get; set; } = true;
    /// <summary>Apps not opened for this many days are marked unused; 0 turns the check off.</summary>
    public int UnusedDays { get; set; } = 90;
    /// <summary>Untick unused apps (the review screen can tick them again).</summary>
    public bool UntickUnused { get; set; } = true;
    /// <summary>Never unticked for being unused: Steam, Bitwarden and the bundle's priority.json.</summary>
    public List<string> KeepAppIds { get; set; } = ["Valve.Steam", "Bitwarden.Bitwarden"];
    /// <summary>List the biggest files and folders on the OS drive.</summary>
    public bool FindBigItems { get; set; } = true;
    public BigItemOptions BigItems { get; set; } = new();
}

public sealed class ScanOutcome
{
    public ScanResult Result { get; init; } = new();
    public string? WingetExportJson { get; init; }
    public RecipeSet Recipes { get; init; } = new();
    public PathTokens Tokens { get; init; } = new([]);
    /// <summary>Recipe paths the bundle copies, for re-describing big items after review changes (user and config folders come from the scan).</summary>
    public List<CopyRoot> CopyRoots { get; init; } = new();
    public List<string> PortableFolders { get; init; } = new();
}

/// <summary>
/// Runs every M1 scanner in order. Read-only: the only file it writes is winget's export into
/// <see cref="ScanOptions.WorkDir"/>.
/// </summary>
public sealed class InventoryService
{
    private readonly IFileSystem _fs;
    private readonly IRegistryReader _reg;
    private readonly IProcessRunner _proc;
    private readonly ISystemInfo _sys;

    public InventoryService(IFileSystem fs, IRegistryReader reg, IProcessRunner proc, ISystemInfo sys)
    {
        _fs = fs;
        _reg = reg;
        _proc = proc;
        _sys = sys;
    }

    public async Task<ScanOutcome> ScanAsync(ScanOptions opt, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var scan = new ScanResult { CapturedAtUtc = DateTime.UtcNow };
        var findings = scan.Findings;
        void Step(string s)
        {
            scan.ScanLog.Add($"{DateTime.Now:HH:mm:ss} {s}");
            progress?.Report(s);
        }

        Step("Reading machine info and drives");
        scan.Machine = _sys.GetMachine();
        scan.Drives = _sys.GetDrives().ToList();
        var tokens = PathTokens.FromSystem(_sys);
        if (scan.Machine.Elevated)
            findings.Add(new Finding(Severity.Info, "Scan", "Running as administrator. If you elevated with a different account, per-user apps and AppData belong to that account."));

        Step("Loading recipes");
        var recipes = RecipeLoader.LoadAll(_fs, opt.RecipeFolders);
        foreach (var e in recipes.Errors) findings.Add(new Finding(Severity.Warning, "Recipes", $"{PathUtil.GetFileName(e.Source)}: {e.Message}"));

        Step("Reading registry uninstall keys");
        var raw = new RegistryUninstallScanner(_reg).ReadRaw();
        var apps = RegistryUninstallScanner.ToApps(raw);
        foreach (var a in apps) AppClassifier.Classify(a);
        Step($"Found {apps.Count} programs in the registry");

        Step("Running winget export and list");
        var winget = new WingetScanner(_proc, _fs);
        WingetData wd;
        var exportFile = PathUtil.Combine(opt.WorkDir, "apps.json");
        wd = await winget.ScanAsync(exportFile, ct);
        scan.WingetVersion = wd.Version;
        foreach (var p in wd.Problems)
            findings.Add(new Finding(wd.Available ? Severity.Warning : Severity.Error, "winget", p));
        if (!wd.Available)
            findings.Add(new Finding(Severity.Error, "winget", "Without winget nothing can reinstall automatically. Install or update App Installer from the Microsoft Store, then scan again."));
        else Step($"winget {wd.Version}: {wd.Export?.Packages.Count ?? 0} packages exported, {wd.ListRows.Count} rows listed");

        if (opt.ScanStore)
        {
            Step("Reading Store apps");
            var (pkgs, err) = await new StoreScanner(_proc).ScanAsync(ct);
            if (err is not null) findings.Add(new Finding(Severity.Info, "Store apps", "Get-AppxPackage failed: " + err));
            foreach (var p in pkgs)
            {
                // Skip Store packages that winget already exported under the msstore source by name.
                var friendly = StoreScanner.FriendlyName(p);
                if (apps.Any(a => NameMatcher.NameSimilarity(a.Name, friendly) >= 0.85)) continue;
                apps.Add(StoreScanner.ToApp(p));
            }
        }

        Step("Finding game libraries");
        scan.Libraries = new LibraryScanner(_fs, _reg, _sys).Scan(raw, scan.Drives, findings);
        MarkGames(apps, scan.Libraries);

        Step("Matching apps to winget");
        SavedMatches? saved = null;
        if (opt.SavedMatchesFile is not null && _fs.FileExists(opt.SavedMatchesFile))
        {
            try { saved = SavedMatches.Load(_fs.ReadAllText(opt.SavedMatchesFile)); }
            catch (Exception ex) { findings.Add(new Finding(Severity.Warning, "Matches", $"matches.json is unreadable and was ignored: {ex.Message}")); }
        }
        var matcher = new AppMatcher(new MatchOptions { UseSearch = opt.UseWingetSearch && wd.Available, MaxSearches = opt.MaxWingetSearches })
        {
            AppClassifierHook = AppClassifier.Classify,
        };
        apps = await matcher.MatchAsync(apps, wd.Export, wd.ListRows, saved, wd.Available ? winget.SearchAsync : null, progress, ct);
        StoreScanner.KeepMatched(apps);

        if (opt.PortableFolders.Count > 0)
        {
            Step("Reading portable folders");
            apps.AddRange(new PortableScanner(_fs, _sys).Scan(opt.PortableFolders, findings, ct));
        }

        Step("Matching recipes");
        var pathOnly = RecipeMatcher.Apply(recipes.Recipes, apps, _fs, tokens);
        foreach (var r in pathOnly)
            findings.Add(new Finding(Severity.Info, "Recipes", $"Recipe `{r.Id}` matched by its files ({r.Match.PathExists}) rather than an installed program."));
        foreach (var a in apps) AppMatcher.AssignTier(a);
        foreach (var a in apps.Where(a => a.Category == AppCategory.DriverPackage)) a.Notes.Add("Install fresh from the vendor (spec §8)");
        var parts = ComponentRules.Apply(apps);
        if (parts > 0) Step($"Left out {parts} component(s) that come back with their parent app");

        if (opt.UnusedDays > 0)
        {
            Step("Checking when each app was last opened");
            var lu = new LastUsedScanner(_fs, _reg, _sys);
            var ev = lu.Read();
            lu.Apply(apps, ev);
            var known = apps.Count(a => a.LastUsedUtc is not null);
            var off = LastUsedScanner.MarkUnused(apps, DateTime.UtcNow, opt.UnusedDays, opt.KeepAppIds, opt.UntickUnused);
            Step($"Last opened known for {known} of {apps.Count} apps{(ev.PrefetchReadable ? "" : " (Prefetch unreadable; run as administrator for more)")}; {off} not opened in {opt.UnusedDays} days left out");
            if (off > 0) findings.Add(new Finding(Severity.Info, "Cleanup", $"{off} app(s) weren't opened in the last {opt.UnusedDays} days and were left out. Tick them on the Apps tab to keep them."));
        }

        DownloadsInstallerFinder.Attach(_fs, _sys.KnownFolder("Downloads"), apps.Where(a => a.Tier == Tier.D && a.Include));
        scan.Apps = apps.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();

        if (opt.ScanDrivers)
        {
            Step("Listing third-party drivers");
            var (drivers, err) = await new DriverScanner(_proc).ScanAsync(ct);
            if (err is not null) findings.Add(new Finding(Severity.Warning, "Drivers", "Driver list failed: " + err));
            scan.Drivers = drivers;
            var nics = drivers.Where(d => d.IsNetwork).ToList();
            if (err is null) findings.Add(nics.Count > 0
                ? new Finding(Severity.Info, "Drivers", $"Network driver(s) to keep for the network rescue step: {string.Join("; ", nics.Select(n => $"{n.DeviceName} ({n.Provider} {n.Version})"))}.")
                : new Finding(Severity.Info, "Drivers", "No third-party network driver found: your network adapter uses a driver that ships with Windows."));
        }

        Step("Sizing user folders");
        scan.UserFolders = new UserFolderScanner(_fs, _sys).Scan(opt.MeasureUserFolders, opt.IncludeDownloads, findings, ct);

        if (opt.SuggestConfigs)
        {
            Step("Looking for config folders to carry over");
            var recipePaths = recipes.Recipes
                .SelectMany(r => r.Capture.Files.Select(f => (r.Id, tokens.Expand(f.Path))))
                .ToList();
            var gameNames = scan.Libraries.SelectMany(l => l.Games).Concat(scan.Apps.Where(a => a.Notes.Contains("steam-game")).Select(a => a.Name))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            scan.ConfigSuggestions = new RecipeSuggester(_fs, _sys, tokens).Scan(scan.Apps, gameNames, recipePaths, ct);
        }

        var copyRoots = new List<CopyRoot>();
        if (opt.FindBigItems)
        {
            Step($"Finding the biggest files and folders on {_sys.OsDrive}");
            var recipeIds = scan.Apps.Where(a => a.Include).SelectMany(a => a.Recipes).ToHashSet(StringComparer.OrdinalIgnoreCase);
            copyRoots.AddRange(recipes.Recipes.Where(r => recipeIds.Contains(r.Id))
                .SelectMany(r => r.Capture.Files.Select(f => new CopyRoot(tokens.Expand(f.Path), $"{r.Name ?? r.Id} settings"))));
            scan.BigItems = new BigItemScanner(_fs, _sys).Scan(scan, BigItemScanner.Roots(copyRoots, scan.ConfigSuggestions), opt.PortableFolders, opt.BigItems, findings, ct);
            var kept = scan.BigItems.Where(b => b.CopiedByRekit && !b.Include).ToList();
            Step($"{scan.BigItems.Count} big items on {_sys.OsDrive}; {kept.Count} kept out of the bundle ({Format.Bytes(kept.Sum(k => k.SizeBytes))})");
        }

        var likely = scan.Apps.Count(a => a.Include && a.Match == MatchConfidence.Likely);
        if (likely > 0) findings.Add(new Finding(Severity.Warning, "Matches", $"{likely} app(s) were matched by name. Confirm them on the review screen."));
        foreach (var a in scan.Apps) a.Notes.Remove("steam-game");
        Step("Scan finished");
        return new ScanOutcome { Result = scan, WingetExportJson = wd.ExportJson, Recipes = recipes, Tokens = tokens, CopyRoots = copyRoots, PortableFolders = opt.PortableFolders.ToList() };
    }

    /// <summary>Games installed in a known library are re-linked, not reinstalled (spec §7).</summary>
    public static void MarkGames(IEnumerable<AppEntry> apps, IReadOnlyList<LibraryEntry> libs)
    {
        foreach (var a in apps)
        {
            var inLib = a.InstallLocation is not null && libs.Any(l => l.GamePaths.Any(g => PathUtil.IsUnder(a.InstallLocation, g)));
            if (!inLib && !a.Notes.Contains("steam-game")) continue;
            a.Include = false;
            a.Notes.Add("Game: re-linked from its library, not reinstalled");
        }
    }
}
