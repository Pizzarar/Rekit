using System.Text.Json;
using Rebuild.Core.Abstractions;

namespace Rebuild.Inventory.Scanners;

public static class PowerShell
{
    /// <summary>Runs Windows PowerShell with a read-only script and returns its JSON output, or null.</summary>
    public static async Task<(JsonElement? Json, string? Error)> RunJsonAsync(IProcessRunner proc, string script, TimeSpan timeout, CancellationToken ct)
    {
        var full = "$ErrorActionPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; " + script;
        var r = await proc.RunAsync("powershell.exe", ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", full], timeout, ct);
        if (!r.Started) return (null, r.StartError);
        if (r.TimedOut) return (null, "timed out");
        var text = r.StdOut.Trim();
        if (text.Length == 0) return (null, r.ExitCode == 0 ? null : $"exit {r.ExitCode}: {r.StdErr.Trim()}");
        try
        {
            using var doc = JsonDocument.Parse(text);
            return (doc.RootElement.Clone(), null);
        }
        catch (JsonException ex)
        {
            return (null, "unreadable output: " + ex.Message);
        }
    }
}
