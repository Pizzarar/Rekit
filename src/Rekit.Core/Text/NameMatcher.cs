using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Rekit.Core.Text;

/// <summary>Fuzzy name/publisher comparison used to correlate registry entries with winget ids.</summary>
public static partial class NameMatcher
{
    private static readonly HashSet<string> NoiseTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "x64", "x86", "amd64", "arm64", "64", "32", "bit", "64bit", "32bit", "win64", "win32", "windows",
        "the", "for", "and", "version", "edition", "setup", "installer", "inc", "llc", "ltd", "corp",
        "corporation", "co", "gmbh", "ag", "sa", "srl", "limited", "company", "software", "technologies",
        "en", "us", "en-us", "machine", "wide", "user", "only", "a", "of",
    };

    [GeneratedRegex(@"\b\d+(\.\d+){1,}\b|\bv\d+(\.\d+)*\b|\(.*?\)|\[.*?\]")]
    private static partial Regex VersionOrBracket();

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex NonAlnum();

    [GeneratedRegex(@"(?<=[a-z])(?=[A-Z])")]
    private static partial Regex CamelSplit();

    public static string Normalize(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var t = RemoveDiacritics(s);
        t = VersionOrBracket().Replace(t, " ");
        t = NonAlnum().Replace(t, " ").ToLowerInvariant();
        return string.Join(' ', t.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !NoiseTokens.Contains(w)));
    }

    public static string[] Tokens(string? s) =>
        Normalize(s).Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();

    /// <summary>Tokens of a winget id ("Microsoft.VisualStudioCode" → microsoft, visual, studio, code, visualstudiocode).</summary>
    public static string[] IdTokens(string id)
    {
        var parts = id.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var list = new List<string>();
        foreach (var part in parts)
        {
            list.Add(part.ToLowerInvariant());
            var camel = CamelSplit().Replace(part, " ");
            list.AddRange(Tokens(camel));
        }
        return list.Where(t => t.Length > 0 && !NoiseTokens.Contains(t)).Distinct().ToArray();
    }

    /// <summary>Publisher part of a winget id ("Valve" for "Valve.Steam").</summary>
    public static string IdPublisher(string id)
    {
        var i = id.IndexOf('.');
        return i > 0 ? id[..i] : id;
    }

    /// <summary>Sørensen–Dice coefficient over token sets.</summary>
    public static double TokenDice(IReadOnlyCollection<string> a, IReadOnlyCollection<string> b)
    {
        if (a.Count == 0 || b.Count == 0) return 0;
        var common = a.Count(x => b.Contains(x));
        return 2.0 * common / (a.Count + b.Count);
    }

    /// <summary>Share of <paramref name="needle"/> tokens found in <paramref name="hay"/>.</summary>
    public static double Coverage(IReadOnlyCollection<string> needle, IReadOnlyCollection<string> hay)
    {
        if (needle.Count == 0) return 0;
        return (double)needle.Count(hay.Contains) / needle.Count;
    }

    public static double LevenshteinRatio(string a, string b)
    {
        if (a.Length == 0 && b.Length == 0) return 1;
        if (a.Length == 0 || b.Length == 0) return 0;
        var d = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) d[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            var prev = d[0];
            d[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var tmp = d[j];
                d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), prev + (a[i - 1] == b[j - 1] ? 0 : 1));
                prev = tmp;
            }
        }
        return 1.0 - (double)d[b.Length] / Math.Max(a.Length, b.Length);
    }

    /// <summary>0..1 similarity of two display names.</summary>
    public static double NameSimilarity(string? a, string? b)
    {
        var na = Normalize(a);
        var nb = Normalize(b);
        if (na.Length == 0 || nb.Length == 0) return 0;
        if (na == nb) return 1;
        var ta = na.Split(' ');
        var tb = nb.Split(' ');
        var dice = TokenDice(ta, tb);
        var lev = LevenshteinRatio(na.Replace(" ", ""), nb.Replace(" ", ""));
        return Math.Max(dice, lev);
    }

    /// <summary>
    /// Compares a display name with a name that winget truncated ("Microsoft Visual C++ 2015-2022 Redistr…").
    /// </summary>
    public static bool IsTruncated(string s) { var t = s.TrimEnd(); return t.EndsWith('…') || t.EndsWith("..."); }

    public static string TruncatedPrefix(string s) => s.TrimEnd().TrimEnd('…', '.').TrimEnd();

    public static bool TruncatedEquals(string full, string maybeTruncated)
    {
        var t = maybeTruncated.TrimEnd();
        if (t.EndsWith('…') || t.EndsWith("..."))
        {
            var prefix = t.TrimEnd('…', '.').TrimEnd();
            return prefix.Length >= 4 && full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }
        return string.Equals(full.Trim(), t, StringComparison.OrdinalIgnoreCase);
    }

    public static double PublisherSimilarity(string? publisher, string wingetId)
    {
        if (string.IsNullOrWhiteSpace(publisher)) return 0;
        var pubTokens = Tokens(publisher);
        var idPub = IdTokens(IdPublisher(wingetId));
        if (pubTokens.Length == 0 || idPub.Length == 0) return 0;
        var cov = Math.Max(Coverage(idPub, pubTokens), Coverage(pubTokens, idPub));
        var lev = LevenshteinRatio(string.Concat(pubTokens), IdPublisher(wingetId).ToLowerInvariant());
        return Math.Max(cov, lev);
    }

    /// <summary>1 if equal, 0.7 if same major.minor, else 0. Null/unknown versions score 0.5 (neutral).</summary>
    public static double VersionSimilarity(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b) || b.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) return 0.5;
        a = a.Trim().TrimStart('v', 'V');
        b = b.Trim().TrimStart('v', 'V').TrimStart('>', '<', ' ');
        if (a.Equals(b, StringComparison.OrdinalIgnoreCase)) return 1;
        var pa = a.Split('.', '-', ' ');
        var pb = b.Split('.', '-', ' ');
        if (pa.Length >= 2 && pb.Length >= 2 && pa[0] == pb[0] && pa[1] == pb[1]) return 0.7;
        if (pa[0] == pb[0]) return 0.4;
        return 0;
    }

    public static string Slug(string s)
    {
        var n = Normalize(s);
        return n.Length == 0 ? "item" : n.Replace(' ', '-');
    }

    private static string RemoveDiacritics(string s)
    {
        var norm = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(norm.Length);
        foreach (var c in norm)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
