namespace Rekit.Engine.Windows;

/// <summary>Splits a command-line string into arguments (double quotes group). Platform-neutral.</summary>
public static class WindowsArgs
{
    public static List<string> Split(string args)
    {
        var list = new List<string>();
        var cur = new System.Text.StringBuilder();
        var quoted = false;
        var any = false;
        foreach (var c in args)
        {
            if (c == '"') { quoted = !quoted; any = true; continue; }
            if (char.IsWhiteSpace(c) && !quoted)
            {
                if (cur.Length > 0 || any) { list.Add(cur.ToString()); cur.Clear(); any = false; }
                continue;
            }
            cur.Append(c);
        }
        if (cur.Length > 0 || any) list.Add(cur.ToString());
        return list;
    }
}
