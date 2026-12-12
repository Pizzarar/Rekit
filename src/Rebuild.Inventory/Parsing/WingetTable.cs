namespace Rebuild.Inventory.Parsing;

public sealed record WingetRow(string Name, string Id, string? Version, string? Available, string? Source, string? Match)
{
    /// <summary>winget ids for things it can't map to a source look like ARP\Machine\X64\{GUID} or MSIX\Pkg_1.0_x64__hash.</summary>
    public bool IsLocalOnly => Id.StartsWith("ARP\\", StringComparison.OrdinalIgnoreCase) || Id.StartsWith("MSIX\\", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Parses winget's table output (list / search). Used only as a hint: the export JSON is the source of truth
/// (spec §2). Column positions come from the header line above the row of dashes, so localized headers still
/// work as long as the column order is Name, Id, Version, [Match], [Available], Source.
/// </summary>
public static class WingetTableParser
{
    public static List<WingetRow> Parse(string output)
    {
        var rows = new List<WingetRow>();
        var lines = output.Replace("\r\n", "\n").Split('\n')
            .Select(l => { var i = l.LastIndexOf('\r'); return i >= 0 ? l[(i + 1)..] : l; })
            .Select(StripSpinner)
            .ToList();

        for (var i = 1; i < lines.Count; i++)
        {
            if (!IsDashLine(lines[i])) continue;
            var header = lines[i - 1];
            var cols = HeaderColumns(header);
            if (cols.Count < 2) continue;
            for (var j = i + 1; j < lines.Count; j++)
            {
                var line = lines[j];
                if (string.IsNullOrWhiteSpace(line)) break;
                if (j + 1 < lines.Count && IsDashLine(lines[j + 1])) break; // next table's header
                var cells = Slice(line, cols);
                if (cells.Count < 2 || string.IsNullOrWhiteSpace(cells[1])) continue;
                // Footer lines like "12 upgrades available." have no id column content that looks like an id.
                if (cells[1].Contains(' ') && !cells[1].StartsWith("ARP\\", StringComparison.OrdinalIgnoreCase)) continue;
                rows.Add(Map(header, cols, cells));
            }
        }
        return rows;
    }

    private static string StripSpinner(string l)
    {
        // winget draws a spinner/progress bar with -\|/ and block characters before the table.
        var t = l.TrimStart();
        if (t.Length > 0 && "-\\|/".Contains(t[0]) && t.Trim().Length <= 2) return "";
        if (t.Contains('█') || t.Contains('▒')) return "";
        return l;
    }

    private static bool IsDashLine(string l)
    {
        var t = l.Trim();
        return t.Length >= 10 && t.All(c => c == '-' || c == '─');
    }

    private static List<int> HeaderColumns(string header)
    {
        var cols = new List<int>();
        for (var k = 0; k < header.Length; k++)
        {
            if (header[k] != ' ' && (k == 0 || header[k - 1] == ' '))
                cols.Add(k);
        }
        return cols;
    }

    private static List<string> Slice(string line, List<int> cols)
    {
        var cells = new List<string>();
        for (var c = 0; c < cols.Count; c++)
        {
            var start = cols[c];
            var end = c + 1 < cols.Count ? cols[c + 1] : line.Length;
            if (start >= line.Length) { cells.Add(""); continue; }
            end = Math.Min(end, line.Length);
            cells.Add(line[start..end].Trim());
        }
        // Defensive: if the id cell came out empty, re-split the line by runs of 2+ spaces.
        if (cells.Count >= 2 && cells[1].Length == 0)
        {
            var parts = System.Text.RegularExpressions.Regex.Split(line.Trim(), @"\s{2,}");
            if (parts.Length >= 2) return parts.ToList();
        }
        return cells;
    }

    private static WingetRow Map(string header, List<int> cols, List<string> cells)
    {
        string Get(int i) => i < cells.Count ? cells[i] : "";
        var titles = cols.Select((c, i) => header[c..(i + 1 < cols.Count ? cols[i + 1] : header.Length)].Trim().ToLowerInvariant()).ToList();
        int Find(params string[] names) => titles.FindIndex(t => names.Any(n => t.StartsWith(n, StringComparison.Ordinal)));

        var name = Get(0);
        var id = Get(1);
        var verIdx = 2;
        var matchIdx = Find("match");
        var availIdx = Find("available");
        var sourceIdx = Find("source");
        // Unknown/localized headers: assume the last column is Source when there are 4+ columns.
        if (sourceIdx < 0 && cols.Count >= 4) sourceIdx = cols.Count - 1;
        string? N(int i) => i >= 0 && i < cells.Count && cells[i].Length > 0 ? cells[i] : null;
        return new WingetRow(name, id, N(verIdx), N(availIdx), N(sourceIdx), N(matchIdx));
    }
}
