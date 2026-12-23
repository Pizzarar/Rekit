using Rekit.Core.Abstractions;
using Rekit.Core.Models;
using Rekit.Inventory.Parsing;

namespace Rekit.Inventory.Scanners;

public sealed record AppxPackage(string Name, string PackageFamilyName, string? Version, string? Publisher, string? InstallLocation, bool NonRemovable);

/// <summary>User-installed Store packages via Get-AppxPackage (spec §4).</summary>
public sealed class StoreScanner
{
    private readonly IProcessRunner _proc;
    public StoreScanner(IProcessRunner proc) => _proc = proc;

    public const string Script =
        "Get-AppxPackage | Where-Object { -not $_.IsFramework -and -not $_.IsResourcePackage -and -not $_.IsBundle -and $_.SignatureKind -eq 'Store' } | " +
        "Select-Object Name, PackageFamilyName, @{n='Version';e={$_.Version.ToString()}}, Publisher, InstallLocation, NonRemovable | ConvertTo-Json -Compress";

    public async Task<(List<AppxPackage> Packages, string? Error)> ScanAsync(CancellationToken ct)
    {
        var (json, err) = await PowerShell.RunJsonAsync(_proc, Script, TimeSpan.FromMinutes(2), ct);
        if (json is null) return ([], err);
        return (Parse(json.Value), null);
    }

    public static List<AppxPackage> Parse(System.Text.Json.JsonElement root) =>
        JsonUtil.Items(root)
            .Select(e => new AppxPackage(
                JsonUtil.Str(e, "Name") ?? "",
                JsonUtil.Str(e, "PackageFamilyName") ?? "",
                JsonUtil.Str(e, "Version"),
                JsonUtil.Str(e, "Publisher"),
                JsonUtil.Str(e, "InstallLocation"),
                JsonUtil.Bool(e, "NonRemovable")))
            .Where(p => p.Name.Length > 0 && !p.NonRemovable)
            .ToList();

    /// <summary>Packages that ship with Windows or come back on their own.</summary>
    public static bool LooksInbox(AppxPackage p) =>
        p.Name.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase) ||
        p.Name.StartsWith("MicrosoftWindows.", StringComparison.OrdinalIgnoreCase) ||
        p.Name.StartsWith("MicrosoftCorporationII.", StringComparison.OrdinalIgnoreCase) ||
        p.Name.StartsWith("Windows.", StringComparison.OrdinalIgnoreCase) ||
        p.Name.Contains("AppUp.Intel", StringComparison.OrdinalIgnoreCase) ||
        p.Name.StartsWith("NVIDIACorp.", StringComparison.OrdinalIgnoreCase) ||
        p.Name.StartsWith("RealtekSemiconductorCorp.", StringComparison.OrdinalIgnoreCase) ||
        p.Name.StartsWith("AdvancedMicroDevicesInc", StringComparison.OrdinalIgnoreCase);

    /// <summary>"SpotifyAB.SpotifyMusic" → "Spotify Music".</summary>
    public static string FriendlyName(AppxPackage p)
    {
        var last = p.Name.Contains('.') ? p.Name[(p.Name.IndexOf('.') + 1)..] : p.Name;
        return System.Text.RegularExpressions.Regex.Replace(last, @"(?<=[a-z])(?=[A-Z])|\.", " ").Trim();
    }

    public static AppEntry ToApp(AppxPackage p)
    {
        var name = FriendlyName(p);
        var inbox = LooksInbox(p);
        var app = new AppEntry
        {
            Key = "appx-" + p.PackageFamilyName,
            Name = name,
            Publisher = p.Publisher is { } pub && pub.StartsWith("CN=", StringComparison.OrdinalIgnoreCase) ? pub[3..].Split(',')[0] : p.Publisher,
            Version = p.Version,
            InstallLocation = p.InstallLocation,
            Scope = InstallScope.User,
            Category = AppCategory.StoreApp,
            PackageFamilyName = p.PackageFamilyName,
            HelpLink = "https://apps.microsoft.com/search?query=" + Uri.EscapeDataString(name),
            Include = !inbox,
        };
        app.FoundIn.Add("appx");
        if (inbox)
        {
            app.Notes.Add(InboxNote);
            app.ExcludedReason = InboxNote;
        }
        return app;
    }

    public const string InboxNote = "Probably comes with Windows or a driver";

    /// <summary>
    /// The publisher only suggests an app came with Windows (Sysinternals, PowerToys and Minecraft are Microsoft's too).
    /// Once winget knows exactly which package it is, reinstall it: if Windows did bring it, restore just skips it.
    /// </summary>
    public static void KeepMatched(IEnumerable<AppEntry> apps)
    {
        foreach (var a in apps.Where(a => a.ExcludedReason == InboxNote && a.WingetId is not null && (a.Match is MatchConfidence.Exact or MatchConfidence.Confirmed)))
        {
            a.ExcludedReason = null;
            a.Notes.Remove(InboxNote);
            a.Include = !a.Notes.Any(n => n.StartsWith("Game:", StringComparison.Ordinal));
        }
    }
}
