namespace Rekit.Engine.Browsers;

/// <summary>A small INI reader/writer that keeps section and key order (Firefox's profiles.ini and installs.ini).</summary>
public sealed class IniFile
{
    public sealed class Section(string name)
    {
        public string Name { get; set; } = name;
        public List<KeyValuePair<string, string>> Values { get; } = new();

        public string? Get(string key) => Values.FirstOrDefault(v => v.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) is { Key: not null } kv ? kv.Value : null;

        public void Set(string key, string value)
        {
            var i = Values.FindIndex(v => v.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (i >= 0) Values[i] = new(Values[i].Key, value);
            else Values.Add(new(key, value));
        }

        public void Remove(string key) => Values.RemoveAll(v => v.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    }

    public List<Section> Sections { get; } = new();

    public static IniFile Parse(string text)
    {
        var ini = new IniFile();
        Section? cur = null;
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim().TrimStart('﻿');
            if (line.Length == 0 || line[0] is ';' or '#') continue;
            if (line[0] == '[' && line.EndsWith(']'))
            {
                cur = new Section(line[1..^1].Trim());
                ini.Sections.Add(cur);
                continue;
            }
            var eq = line.IndexOf('=');
            if (eq <= 0 || cur is null) continue;
            cur.Values.Add(new(line[..eq].Trim(), line[(eq + 1)..].Trim()));
        }
        return ini;
    }

    public Section? Find(string name) => Sections.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public Section GetOrAdd(string name)
    {
        var s = Find(name);
        if (s is not null) return s;
        s = new Section(name);
        Sections.Add(s);
        return s;
    }

    public override string ToString()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var s in Sections)
        {
            sb.Append('[').Append(s.Name).Append("]\r\n");
            foreach (var kv in s.Values) sb.Append(kv.Key).Append('=').Append(kv.Value).Append("\r\n");
            sb.Append("\r\n");
        }
        return sb.ToString();
    }
}
