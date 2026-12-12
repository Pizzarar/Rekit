using Rekit.Core.Nvidia;

namespace Rekit.Engine.Nvidia;

/// <summary>Compares the captured settings with what the driver holds now (Rekit.exe --nvidia-diff).</summary>
public static class NvidiaDiff
{
    public static List<string> Compare(NvidiaCapture captured, NvidiaCapture now)
    {
        var lines = new List<string>();
        foreach (var p in captured.Profiles)
        {
            var cur = now.Profiles.FirstOrDefault(x => x.IsBase == p.IsBase && (p.IsBase || x.Name == p.Name));
            var label = p.IsBase ? "Global" : p.Name;
            foreach (var s in p.Settings.Where(s => s.Type != NvSettingType.Binary))
            {
                var c = cur?.Settings.FirstOrDefault(x => x.Id == s.Id);
                var want = Value(s);
                if (c is null) lines.Add($"{label} / {s.Name ?? "0x" + s.Id.ToString("x8")}: missing (wanted {want})");
                else if (Value(c) != want) lines.Add($"{label} / {s.Name ?? "0x" + s.Id.ToString("x8")}: {Value(c)}, wanted {want}");
            }
            foreach (var a in p.Apps.Where(a => cur?.Apps.Any(x => x.AppName.Equals(a.AppName, StringComparison.OrdinalIgnoreCase)) != true))
                lines.Add($"{label}: program {a.AppName} not attached");
        }
        return lines;
    }

    private static string Value(NvSetting s) => s.Type == NvSettingType.Dword ? $"0x{s.DwordValue ?? 0:x8}" : $"\"{s.StringValue}\"";
}
