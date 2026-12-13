using System.Text.RegularExpressions;
using Rekit.Core.Abstractions;
using Rekit.Core.Models;
using Rekit.Core.Text;

namespace Rekit.Inventory.Scanners;

/// <summary>A raw uninstall-key entry, kept for the library scanner (EA/Blizzard/Ubisoft install paths).</summary>
public sealed record UninstallEntry(
    string KeyName, string Hive, string DisplayName, string? Version, string? Publisher, string? InstallLocation,
    string? UninstallString, string? HelpLink, long? EstimatedSizeKb, InstallScope Scope);

/// <summary>Reads HKLM (64 and 32-bit views) and HKCU Uninstall keys (spec §4).</summary>
public sealed partial class RegistryUninstallScanner
{
    public const string UninstallPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private readonly IRegistryReader _reg;
    public RegistryUninstallScanner(IRegistryReader reg) => _reg = reg;

    [GeneratedRegex(@"^KB\d{6,}$", RegexOptions.IgnoreCase)]
    private static partial Regex KbKey();

    public List<UninstallEntry> ReadRaw()
    {
        var list = new List<UninstallEntry>();
        foreach (var (hive, view, label) in new[]
                 {
                     (RegHive.LocalMachine, RegView.Registry64, "HKLM64"),
                     (RegHive.LocalMachine, RegView.Registry32, "HKLM32"),
                     (RegHive.CurrentUser, RegView.Registry64, "HKCU"),
                 })
        {
            foreach (var sub in _reg.GetSubKeyNames(hive, view, UninstallPath))
            {
                var path = UninstallPath + "\\" + sub;
                string? S(string n) => _reg.GetValue(hive, view, path, n)?.ToString()?.Trim() is { Length: > 0 } v ? v : null;
                var name = S("DisplayName");
                if (name is null) continue;
                if (KbKey().IsMatch(sub)) continue;
                if (S("ParentKeyName") is not null) continue;
                var release = S("ReleaseType");
                if (release is not null && (release.Contains("Update", StringComparison.OrdinalIgnoreCase) || release.Contains("Hotfix", StringComparison.OrdinalIgnoreCase))) continue;
                if (_reg.GetValue(hive, view, path, "SystemComponent") is int sc && sc == 1) continue;
                long? size = _reg.GetValue(hive, view, path, "EstimatedSize") is int kb ? kb : null;
                var link = S("URLInfoAbout") ?? S("HelpLink") ?? S("URLUpdateInfo");
                if (link is not null && !link.StartsWith("http", StringComparison.OrdinalIgnoreCase)) link = null;
                list.Add(new UninstallEntry(sub, label, name, S("DisplayVersion"), S("Publisher"), S("InstallLocation")?.Trim('"'),
                    S("UninstallString"), link, size, hive == RegHive.LocalMachine ? InstallScope.Machine : InstallScope.User));
            }
        }
        return list;
    }

    /// <summary>Merge the same app seen in several hives/views into one entry.</summary>
    public static List<AppEntry> ToApps(IEnumerable<UninstallEntry> raw)
    {
        var byKey = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in raw)
        {
            var key = NameMatcher.Normalize(e.DisplayName) + "|" + (e.Version ?? "");
            if (!byKey.TryGetValue(key, out var app))
            {
                app = new AppEntry
                {
                    Key = NameMatcher.Slug(e.DisplayName),
                    Name = e.DisplayName,
                    Publisher = e.Publisher,
                    Version = e.Version,
                    InstallLocation = e.InstallLocation,
                    Scope = e.Scope,
                    HelpLink = e.HelpLink,
                    SizeBytes = e.EstimatedSizeKb * 1024,
                };
                byKey[key] = app;
            }
            app.FoundIn.Add("registry:" + e.Hive);
            if (e.Scope == InstallScope.Machine) app.Scope = InstallScope.Machine;
            app.InstallLocation ??= e.InstallLocation;
            app.HelpLink ??= e.HelpLink;
            app.Publisher ??= e.Publisher;
            app.ProgramDirHint ??= ProgramDirFromUninstall(e.UninstallString);
            if (e.UninstallString?.StartsWith("\"steam://", StringComparison.OrdinalIgnoreCase) == true ||
                e.UninstallString?.Contains("steam://uninstall", StringComparison.OrdinalIgnoreCase) == true ||
                e.KeyName.StartsWith("Steam App ", StringComparison.OrdinalIgnoreCase))
            {
                if (!app.Notes.Contains("steam-game")) app.Notes.Add("steam-game");
            }
        }
        return byKey.Values.ToList();
    }

    /// <summary>"C:\Program Files\VLC\uninstall.exe" /S gives C:\Program Files\VLC. MsiExec and Windows' own folders give null.</summary>
    public static string? ProgramDirFromUninstall(string? uninstall)
    {
        if (string.IsNullOrWhiteSpace(uninstall)) return null;
        var u = uninstall.Trim();
        string exe;
        if (u.StartsWith('"')) { var end = u.IndexOf('"', 1); if (end < 0) return null; exe = u[1..end]; }
        else { var i = u.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); if (i < 0) return null; exe = u[..(i + 4)]; }
        if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || exe.Length < 4 || exe[1] != ':') return null;
        var dir = Rekit.Core.Paths.PathUtil.GetParent(exe);
        if (dir is null) return null;
        if (dir.Contains(@"\Windows\", StringComparison.OrdinalIgnoreCase) || dir.EndsWith(@"\Windows", StringComparison.OrdinalIgnoreCase)) return null;
        if (dir.Contains("Package Cache", StringComparison.OrdinalIgnoreCase)) return null;
        // An uninstaller in a "uninstall" subfolder still lives inside the app's folder.
        if (Rekit.Core.Paths.PathUtil.GetFileName(dir).StartsWith("unins", StringComparison.OrdinalIgnoreCase)) dir = Rekit.Core.Paths.PathUtil.GetParent(dir) ?? dir;
        return dir.Length <= 3 ? null : dir;
    }
}

/// <summary>Sorts apps into runtimes and vendor driver packages (spec §4, §8).</summary>
public static partial class AppClassifier
{
    [GeneratedRegex(@"^Microsoft Visual C\+\+ .*(Redist|Runtime)|^Microsoft (\.NET|ASP\.NET Core|Windows Desktop Runtime)|^Microsoft \.NET Framework|DirectX|^Microsoft Visual Studio Tools for Applications .*Runtime|^Microsoft XNA Framework", RegexOptions.IgnoreCase)]
    private static partial Regex RuntimeName();

    [GeneratedRegex(@"\b(driver|chipset|physx|frameview|usbc|hd audio|graphics|wifi|wi-fi|bluetooth|lan|ethernet|software component)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DriverWords();

    [GeneratedRegex(@"nvidia|advanced micro devices|\bamd\b|intel|realtek|killer|mediatek|qualcomm|broadcom", RegexOptions.IgnoreCase)]
    private static partial Regex DriverVendors();

    [GeneratedRegex(@"^Microsoft\.(VCRedist|DotNet\.(Runtime|DesktopRuntime|AspNetCore|HostingBundle)|DirectX)", RegexOptions.IgnoreCase)]
    private static partial Regex RuntimeId();

    public static void Classify(AppEntry app)
    {
        if (RuntimeName().IsMatch(app.Name) || (app.WingetId ?? app.Key) is { } id && RuntimeId().IsMatch(id))
        {
            // .NET SDKs are dev tools, not runtimes; still installed from winget like apps.
            if (!app.Name.Contains("SDK", StringComparison.OrdinalIgnoreCase)) app.Category = AppCategory.Runtime;
            return;
        }
        var vendorText = (app.Publisher ?? "") + " " + app.Name;
        if (DriverVendors().IsMatch(vendorText) && DriverWords().IsMatch(app.Name))
            app.Category = AppCategory.DriverPackage;
    }
}
