using System.Net;
using System.Text;

namespace Rebuild.Core.Report;

/// <summary>Tiny document model rendered to both Markdown and standalone HTML.</summary>
public sealed class ReportDocument
{
    public string Title { get; set; } = "";
    public List<ReportBlock> Blocks { get; } = new();

    public ReportDocument H2(string text) { Blocks.Add(new ReportBlock.Heading(2, text)); return this; }
    public ReportDocument H3(string text) { Blocks.Add(new ReportBlock.Heading(3, text)); return this; }
    public ReportDocument P(string text) { Blocks.Add(new ReportBlock.Paragraph(text)); return this; }
    public ReportDocument Bullets(IEnumerable<string> items) { Blocks.Add(new ReportBlock.List(items.ToList(), false)); return this; }
    public ReportDocument Checklist(IEnumerable<string> items) { Blocks.Add(new ReportBlock.List(items.ToList(), true)); return this; }
    public ReportDocument Table(string[] headers, IEnumerable<string[]> rows) { Blocks.Add(new ReportBlock.Table(headers, rows.ToList())); return this; }

    public string ToMarkdown()
    {
        var sb = new StringBuilder();
        sb.Append("# ").AppendLine(Title).AppendLine();
        foreach (var b in Blocks)
        {
            switch (b)
            {
                case ReportBlock.Heading h:
                    sb.Append(new string('#', h.Level)).Append(' ').AppendLine(h.Text).AppendLine();
                    break;
                case ReportBlock.Paragraph p:
                    sb.AppendLine(p.Text).AppendLine();
                    break;
                case ReportBlock.List l:
                    foreach (var i in l.Items) sb.Append(l.Checkbox ? "- [ ] " : "- ").AppendLine(i);
                    sb.AppendLine();
                    break;
                case ReportBlock.Table t:
                    if (t.Rows.Count == 0) { sb.AppendLine("_None._").AppendLine(); break; }
                    sb.Append("| ").Append(string.Join(" | ", t.Headers.Select(Md))).AppendLine(" |");
                    sb.Append('|').Append(string.Concat(t.Headers.Select(_ => " --- |"))).AppendLine();
                    foreach (var r in t.Rows) sb.Append("| ").Append(string.Join(" | ", r.Select(Md))).AppendLine(" |");
                    sb.AppendLine();
                    break;
            }
        }
        return sb.ToString();
    }

    public string ToHtml()
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\">");
        sb.Append("<title>").Append(H(Title)).AppendLine("</title>");
        sb.AppendLine("""
<style>
:root { color-scheme: light dark; }
body { font: 14px/1.5 "Segoe UI", system-ui, sans-serif; max-width: 1100px; margin: 2em auto; padding: 0 1em; }
h1 { font-size: 1.6em; } h2 { margin-top: 2em; border-bottom: 1px solid #8884; padding-bottom: .2em; }
table { border-collapse: collapse; width: 100%; margin: .5em 0 1.5em; }
th, td { text-align: left; padding: 4px 8px; border-bottom: 1px solid #8883; vertical-align: top; }
th { background: #8881; }
code { font-family: Consolas, monospace; font-size: .95em; }
li.check { list-style: none; } li.check::before { content: "☐ "; }
</style></head><body>
""");
        sb.Append("<h1>").Append(H(Title)).AppendLine("</h1>");
        foreach (var b in Blocks)
        {
            switch (b)
            {
                case ReportBlock.Heading h:
                    sb.Append($"<h{h.Level}>").Append(H(h.Text)).AppendLine($"</h{h.Level}>");
                    break;
                case ReportBlock.Paragraph p:
                    sb.Append("<p>").Append(Inline(p.Text)).AppendLine("</p>");
                    break;
                case ReportBlock.List l:
                    sb.AppendLine("<ul>");
                    foreach (var i in l.Items) sb.Append(l.Checkbox ? "<li class=\"check\">" : "<li>").Append(Inline(i)).AppendLine("</li>");
                    sb.AppendLine("</ul>");
                    break;
                case ReportBlock.Table t:
                    if (t.Rows.Count == 0) { sb.AppendLine("<p><em>None.</em></p>"); break; }
                    sb.Append("<table><thead><tr>");
                    foreach (var h in t.Headers) sb.Append("<th>").Append(H(h)).Append("</th>");
                    sb.AppendLine("</tr></thead><tbody>");
                    foreach (var r in t.Rows)
                    {
                        sb.Append("<tr>");
                        foreach (var c in r) sb.Append("<td>").Append(Inline(c)).Append("</td>");
                        sb.AppendLine("</tr>");
                    }
                    sb.AppendLine("</tbody></table>");
                    break;
            }
        }
        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    private static string Md(string s) => (s ?? "").Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
    private static string H(string s) => WebUtility.HtmlEncode(s ?? "");

    /// <summary>HTML-encode, then render `code` spans and bare https links.</summary>
    private static string Inline(string s)
    {
        var enc = H(s);
        var sb = new StringBuilder();
        var parts = enc.Split('`');
        for (var i = 0; i < parts.Length; i++)
        {
            if (i % 2 == 1) sb.Append("<code>").Append(parts[i]).Append("</code>");
            else
            {
                var t = System.Text.RegularExpressions.Regex.Replace(parts[i], @"\*\*(.+?)\*\*", "<strong>$1</strong>");
                sb.Append(System.Text.RegularExpressions.Regex.Replace(t, @"https://[^\s<]+", m => $"<a href=\"{m.Value}\">{m.Value}</a>"));
            }
        }
        return sb.ToString();
    }
}

public abstract record ReportBlock
{
    public sealed record Heading(int Level, string Text) : ReportBlock;
    public sealed record Paragraph(string Text) : ReportBlock;
    public sealed record List(IReadOnlyList<string> Items, bool Checkbox) : ReportBlock;
    public sealed record Table(string[] Headers, IReadOnlyList<string[]> Rows) : ReportBlock;
}
