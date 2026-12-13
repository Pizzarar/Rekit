using Rekit.Core.Manifest;
using Rekit.Core.Models;
using Rekit.Core.Text;
using Rekit.Inventory.Parsing;

namespace Rekit.Inventory.Matching;

public sealed class MatchOptions
{
    /// <summary>Run winget search for apps nothing else matched (spec §5 step 2).</summary>
    public bool UseSearch { get; set; } = true;
    public int MaxSearches { get; set; } = 150;
    /// <summary>Export-id heuristic score at or above which a match counts as exact.</summary>
    public double ExportExactThreshold { get; set; } = 0.92;
    public double ExportLikelyThreshold { get; set; } = 0.7;
    public double SearchThreshold { get; set; } = 0.62;
}

/// <summary>
/// Correlates registry/Store entries with winget packages and assigns tiers (spec §5):
/// saved matches → winget's own list correlation → export id heuristics → winget search → unmatched (Tier D).
/// </summary>
public sealed class AppMatcher
{
    private readonly MatchOptions _opt;
    public AppMatcher(MatchOptions? opt = null) => _opt = opt ?? new MatchOptions();

    public static string NormalizeSource(string? source)
    {
        if (string.IsNullOrWhiteSpace(source)) return "";
        return source.Contains("msstore", StringComparison.OrdinalIgnoreCase) || source.Contains("Store", StringComparison.OrdinalIgnoreCase) ? "msstore" : "winget";
    }

    public async Task<List<AppEntry>> MatchAsync(
        List<AppEntry> apps,
        WingetExport? export,
        IReadOnlyList<WingetRow> listRows,
        SavedMatches? saved,
        Func<string, CancellationToken, Task<List<WingetRow>>>? search,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        var exportIds = new Dictionary<string, WingetExportPackage>(StringComparer.OrdinalIgnoreCase);
        if (export is not null)
            foreach (var p in export.Packages) exportIds.TryAdd(p.Id, p);
        var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Assign(AppEntry a, string id, string source, MatchConfidence conf, double score, string method)
        {
            a.WingetId = id;
            a.WingetSource = source;
            a.Match = conf;
            a.MatchScore = score;
            a.MatchMethod = method;
            claimed.Add(id);
        }

        // winget's table cuts long ids ("Microsoft.VisualStud…"); map a cut id back to the one export id it starts.
        string? FullId(string id)
        {
            if (!NameMatcher.IsTruncated(id)) return id;
            var prefix = NameMatcher.TruncatedPrefix(id);
            var hits = exportIds.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
            return hits.Count == 1 ? hits[0] : null;
        }
        listRows = listRows.Select(r => FullId(r.Id) is { } full ? r with { Id = full } : r with { Id = "" }).Where(r => r.Id.Length > 0).ToList();

        var candidates = apps.Where(a => a.Category != AppCategory.Portable).ToList();

        // 1. Saved matches from an earlier review.
        foreach (var a in candidates)
        {
            var s = saved?.Find(a.Name, a.Publisher);
            if (s is null) continue;
            if (s.WingetId is null)
            {
                a.Match = MatchConfidence.Confirmed;
                a.MatchMethod = "saved: no winget package";
                a.MatchScore = 1;
            }
            else Assign(a, s.WingetId, NormalizeSource(s.Source) is { Length: > 0 } src ? src : "winget", MatchConfidence.Confirmed, 1, "saved match");
        }

        // 2. winget's own correlation, read from `winget list`.
        var listById = listRows.Where(r => !r.IsLocalOnly).GroupBy(r => r.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var a in candidates.Where(a => a.Match == MatchConfidence.None && a.MatchMethod is null))
        {
            var rows = listRows.Where(r => !r.IsLocalOnly && NameMatcher.TruncatedEquals(a.Name, r.Name)).ToList();
            if (rows.Count == 0) continue;
            var row = rows.OrderByDescending(r => NameMatcher.VersionSimilarity(a.Version, r.Version)).ThenByDescending(r => exportIds.ContainsKey(r.Id)).First();
            if (claimed.Contains(row.Id)) continue;
            var src = exportIds.TryGetValue(row.Id, out var ep) ? NormalizeSource(ep.SourceName) : NormalizeSource(row.Source);
            if (src.Length == 0) continue;
            Assign(a, row.Id, src, MatchConfidence.Exact, 1, "winget list");
        }

        // 3. Heuristic: registry names vs. unclaimed export ids (they are installed, so a good name match is safe).
        var pairs = new List<(AppEntry App, WingetExportPackage Pkg, double Score)>();
        foreach (var a in candidates.Where(a => a.Match == MatchConfidence.None && a.MatchMethod is null))
        {
            var nt = NameMatcher.Tokens(a.Name);
            if (nt.Length == 0) continue;
            foreach (var p in exportIds.Values.Where(p => !claimed.Contains(p.Id)))
            {
                var score = ExportScore(a, nt, p);
                if (score >= _opt.ExportLikelyThreshold) pairs.Add((a, p, score));
            }
        }
        foreach (var (a, p, score) in pairs.OrderByDescending(x => x.Score))
        {
            if (a.WingetId is not null || claimed.Contains(p.Id)) continue;
            Assign(a, p.Id, NormalizeSource(p.SourceName), score >= _opt.ExportExactThreshold ? MatchConfidence.Exact : MatchConfidence.Likely, score, "export id by name");
        }

        // 4. Export ids nobody claimed: still installed per winget; add them so they reinstall.
        foreach (var p in exportIds.Values.Where(p => !claimed.Contains(p.Id)))
        {
            var name = listById.TryGetValue(p.Id, out var r) ? r.Name.TrimEnd('…') : p.Id;
            var app = new AppEntry
            {
                Key = p.Id,
                Name = name,
                Version = p.Version,
                Category = AppCategory.App,
            };
            app.FoundIn.Add("winget-export");
            AppClassifierHook?.Invoke(app);
            Assign(app, p.Id, NormalizeSource(p.SourceName), MatchConfidence.Exact, 1, "winget export");
            apps.Add(app);
        }

        // 5. winget search for what's left.
        if (_opt.UseSearch && search is not null)
        {
            var todo = candidates
                .Where(a => a.Match == MatchConfidence.None && a.MatchMethod is null && a.Include && a.Category is AppCategory.App or AppCategory.Runtime)
                .Take(_opt.MaxSearches)
                .ToList();
            var n = 0;
            foreach (var a in todo)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report($"winget search {++n}/{todo.Count}: {a.Name}");
                var query = SearchQuery(a.Name);
                if (query.Length < 2) continue;
                List<WingetRow> rows;
                try { rows = await search(query, ct); }
                catch (OperationCanceledException) { throw; }
                catch { continue; }
                var best = rows
                    .Where(r => !r.IsLocalOnly && !NameMatcher.IsTruncated(r.Id) && !claimed.Contains(r.Id) && SearchCompatible(a, r))
                    .Select(r => (Row: r, Score: SearchScore(a, r)))
                    .OrderByDescending(x => x.Score)
                    .FirstOrDefault();
                if (best.Row is not null && best.Score >= _opt.SearchThreshold)
                    Assign(a, best.Row.Id, NormalizeSource(best.Row.Source) is { Length: > 0 } s ? s : (best.Row.Id.Length == 12 && char.IsDigit(best.Row.Id[0]) ? "msstore" : "winget"), MatchConfidence.Likely, best.Score, "winget search");
            }
            if (candidates.Count(a => a.Match == MatchConfidence.None && a.MatchMethod is null && a.Include) > _opt.MaxSearches)
                progress?.Report($"Stopped searching after {_opt.MaxSearches} apps.");
        }

        foreach (var a in apps) AssignTier(a);
        return apps;
    }

    /// <summary>Lets the inventory service classify apps created from export ids.</summary>
    public Action<AppEntry>? AppClassifierHook { get; set; }

    public static void AssignTier(AppEntry a)
    {
        if (a.Category == AppCategory.Portable) { a.Tier = Tier.E; return; }
        if (a.WingetId is not null)
        {
            a.Tier = a.WingetSource == "msstore" ? Tier.B : Tier.A;
            return;
        }
        a.Tier = a.HasInstallerRecipe ? Tier.C : Tier.D;
    }

    public static double ExportScore(AppEntry a, string[] nameTokens, WingetExportPackage p)
    {
        var idTokens = NameMatcher.IdTokens(p.Id);
        var productTokens = NameMatcher.IdTokens(p.Id.Contains('.') ? p.Id[(p.Id.IndexOf('.') + 1)..] : p.Id);
        // All name words appear in the id (e.g. "Steam" in Valve.Steam, "Discord" in Discord.Discord).
        var coverage = NameMatcher.Coverage(nameTokens, idTokens);
        // And the id's product words appear in the name (guards "Microsoft Edge" vs Microsoft.EdgeWebView2Runtime).
        var reverse = NameMatcher.Coverage(productTokens, nameTokens.Concat(NameMatcher.Tokens(a.Publisher)).ToArray());
        var compact = NameMatcher.LevenshteinRatio(string.Concat(nameTokens), string.Concat(productTokens));
        var pub = NameMatcher.PublisherSimilarity(a.Publisher, p.Id);
        var nameScore = Math.Max(0.6 * coverage + 0.4 * reverse, compact);
        var ver = NameMatcher.VersionSimilarity(a.Version, p.Version);
        return Math.Round(0.7 * nameScore + 0.2 * pub + 0.1 * ver, 3);
    }

    private static readonly HashSet<string> SearchFiller = new(StringComparer.OrdinalIgnoreCase) { "app", "desktop", "client" };

    /// <summary>
    /// A search hit has to be the same product, not a neighbour: every word of the installed app's name
    /// is in the hit's name or id ("SQL Server 2025 LocalDB" is not "SQL Server 2025 Developer"), and long
    /// numbers such as years and build numbers agree ("SDK 10.0.26100" is not "SDK 10.0.19041").
    /// </summary>
    public static bool SearchCompatible(AppEntry a, WingetRow r)
    {
        var hay = new HashSet<string>(NameMatcher.Tokens(r.Name.TrimEnd('…')).Concat(NameMatcher.IdTokens(r.Id)), StringComparer.OrdinalIgnoreCase);
        var hayJoined = string.Concat(hay);
        foreach (var w in NameMatcher.Tokens(a.Name))
            if (!SearchFiller.Contains(w) && !hay.Contains(w) && !hayJoined.Contains(w, StringComparison.OrdinalIgnoreCase))
                return false;
        var mine = LongNumbers(a.Name);
        var theirs = LongNumbers(r.Name + " " + r.Id);
        return mine.Count == 0 || theirs.Count == 0 || mine.Overlaps(theirs);
    }

    private static HashSet<string> LongNumbers(string s) =>
        System.Text.RegularExpressions.Regex.Matches(s, @"\d{4,}").Select(m => m.Value).ToHashSet();

    public static double SearchScore(AppEntry a, WingetRow r)
    {
        var name = NameMatcher.NameSimilarity(a.Name, r.Name.TrimEnd('…'));
        var pub = NameMatcher.PublisherSimilarity(a.Publisher, r.Id);
        var ver = NameMatcher.VersionSimilarity(a.Version, r.Version);
        return Math.Round(0.6 * name + 0.25 * pub + 0.15 * ver, 3);
    }

    /// <summary>"Mozilla Firefox (x64 en-US)" → "Mozilla Firefox".</summary>
    public static string SearchQuery(string name)
    {
        var q = System.Text.RegularExpressions.Regex.Replace(name, @"\(.*?\)|\[.*?\]|\b\d+(\.\d+)+\b|\bv\d[\d.]*\b|\b(x64|x86|64-bit|32-bit)\b", " ", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        q = System.Text.RegularExpressions.Regex.Replace(q, @"\s+", " ").Trim(' ', '-', '_', '.');
        var words = q.Split(' ');
        return string.Join(' ', words.Take(4));
    }
}
