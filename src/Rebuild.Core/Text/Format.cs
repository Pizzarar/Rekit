using System.Globalization;

namespace Rebuild.Core.Text;

public static class Format
{
    public static string Bytes(long? bytes)
    {
        if (bytes is null) return "?";
        double b = bytes.Value;
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var u = 0;
        while (b >= 1024 && u < units.Length - 1) { b /= 1024; u++; }
        return u == 0 ? $"{b:0} {units[u]}" : string.Format(CultureInfo.InvariantCulture, "{0:0.#} {1}", b, units[u]);
    }

    public static string Date(DateTime? utc) => utc?.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "?";
}
