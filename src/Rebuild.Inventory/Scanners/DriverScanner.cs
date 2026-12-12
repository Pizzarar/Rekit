using Rebuild.Core.Abstractions;
using Rebuild.Core.Models;
using Rebuild.Inventory.Parsing;

namespace Rebuild.Inventory.Scanners;

/// <summary>
/// Lists third-party drivers (published as oemNN.inf). M1 only lists them; the pnputil export
/// to the bundle is M2.
/// </summary>
public sealed class DriverScanner
{
    private readonly IProcessRunner _proc;
    public DriverScanner(IProcessRunner proc) => _proc = proc;

    public const string Script =
        "Get-CimInstance Win32_PnPSignedDriver | Where-Object { $_.InfName -like 'oem*.inf' } | " +
        "Select-Object DeviceName, DriverProviderName, DriverVersion, InfName, DeviceClass, " +
        "@{n='DriverDate';e={ if ($_.DriverDate) { $_.DriverDate.ToString('yyyy-MM-dd') } }} | ConvertTo-Json -Compress";

    public async Task<(List<DriverEntry> Drivers, string? Error)> ScanAsync(CancellationToken ct)
    {
        var (json, err) = await PowerShell.RunJsonAsync(_proc, Script, TimeSpan.FromMinutes(2), ct);
        if (json is null) return ([], err);
        return (Parse(json.Value), null);
    }

    public static List<DriverEntry> Parse(System.Text.Json.JsonElement root) =>
        JsonUtil.Items(root)
            .Select(e => new DriverEntry
            {
                DeviceName = JsonUtil.Str(e, "DeviceName") ?? "(unnamed device)",
                Provider = JsonUtil.Str(e, "DriverProviderName"),
                Version = JsonUtil.Str(e, "DriverVersion"),
                InfName = JsonUtil.Str(e, "InfName"),
                DeviceClass = JsonUtil.Str(e, "DeviceClass"),
                Date = JsonUtil.Str(e, "DriverDate"),
            })
            .GroupBy(d => (d.InfName ?? "") + "|" + d.DeviceName, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
}
