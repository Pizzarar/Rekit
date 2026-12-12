using System.Text;
using Rekit.Inventory.Parsing;

namespace Rekit.Engine.Libraries;

/// <summary>Writes Valve KeyValues text the way Steam does (tabs, quoted keys and values).</summary>
public static class VdfWriter
{
    public static string Write(VdfNode root)
    {
        var sb = new StringBuilder();
        foreach (var (k, v) in root.Children) WriteNode(sb, k, v, 0);
        return sb.ToString();
    }

    private static void WriteNode(StringBuilder sb, string key, VdfNode node, int depth)
    {
        var indent = new string('\t', depth);
        if (!node.IsObject)
        {
            sb.Append(indent).Append(Quote(key)).Append("\t\t").Append(Quote(node.Value!)).Append('\n');
            return;
        }
        sb.Append(indent).Append(Quote(key)).Append('\n').Append(indent).Append("{\n");
        foreach (var (k, v) in node.Children) WriteNode(sb, k, v, depth + 1);
        sb.Append(indent).Append("}\n");
    }

    public static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
