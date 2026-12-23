using System.Text.RegularExpressions;
using Rekit.Core.Models;

namespace Rekit.Inventory.Matching;

/// <summary>
/// Programs another app installs for itself (Visual Studio's installer and SDK pieces, SQL Server bits it pulls in,
/// Firefox's maintenance service). They aren't separate reinstalls: when their parent app is on the list and will
/// reinstall, they're left out with a note saying which app brings them back. Without the parent they stay manual.
/// </summary>
public static partial class ComponentRules
{
    private sealed record Rule(Regex Component, Regex Parent, string ParentName);

    [GeneratedRegex(@"^vs_|^Microsoft Visual Studio Installer$|^Visual Studio Installer$|\bfrom Visual Studio\b|^Microsoft Visual Studio Tools for Applications|^Microsoft Visual Studio Setup|^VS (JIT Debugger|Script Debugging)|^IIS \d+(\.\d+)? Express|^Microsoft (System CLR Types for SQL Server|SQL Server \d{4} (Management Objects|LocalDB|T-SQL|Data-Tier|Command Line Utilities|Policies|Shared Management)|SQL Server Data-Tier)|^PowerShell Extensions for SQL Server|^Windows SDK AddOn|^Windows (App Certification Kit|Desktop Extension SDK|IoT Extension SDK|Mobile Extension SDK|Team Extension SDK) |^Universal (CRT|General MIDI) |^WinRT Intellisense|^Kits Configuration Installer|^Microsoft Web Deploy|^Entity Framework .* Tools for Visual Studio|^Microsoft (ASP\.NET|\.NET) .* (Targeting Pack|Templates|Toolset)|^ClickOnce Bootstrapper|^icecap_collection|^Microsoft TestPlatform|^Microsoft Azure (Authoring|Compute Emulator|Libraries for \.NET|Storage Emulator)", RegexOptions.IgnoreCase)]
    private static partial Regex VsComponent();

    [GeneratedRegex(@"^(Microsoft )?Visual Studio (Community|Professional|Enterprise|Build Tools|\d{4})|^Visual Studio Build Tools", RegexOptions.IgnoreCase)]
    private static partial Regex VsParent();

    [GeneratedRegex(@"^Mozilla Maintenance Service$", RegexOptions.IgnoreCase)]
    private static partial Regex FirefoxComponent();

    [GeneratedRegex(@"^Mozilla Firefox|^Firefox", RegexOptions.IgnoreCase)]
    private static partial Regex FirefoxParent();

    [GeneratedRegex(@"^Microsoft Windows Application Compatibility Fix Database$|^Microsoft Update Health Tools$|^Update for Windows .*\(KB\d+\)$|^Windows PC Health Check$|^Microsoft Intune Management Extension$|^Teams Machine-Wide Installer$", RegexOptions.IgnoreCase)]
    private static partial Regex WindowsComponent();

    [GeneratedRegex(@"^Microsoft Edge WebView2( Runtime)?$", RegexOptions.IgnoreCase)]
    private static partial Regex WebView();

    private static readonly Rule[] Rules =
    [
        new(VsComponent(), VsParent(), "Visual Studio"),
        new(FirefoxComponent(), FirefoxParent(), "Firefox"),
    ];

    /// <summary>Leaves out components whose parent reinstalls. Returns how many were left out.</summary>
    public static int Apply(IList<AppEntry> apps)
    {
        var n = 0;
        // Windows 11 ships WebView2 and updates it in the background. In the middle of an update it can look like an
        // ordinary app, once under its name and once more under its winget id.
        foreach (var a in apps.Where(a => a.Include && (WebView().IsMatch(a.Name) || string.Equals(a.WingetId, "Microsoft.EdgeWebView2Runtime", StringComparison.OrdinalIgnoreCase))))
        {
            Leave(a, "Part of Windows; it comes back with Windows itself");
            n++;
        }
        foreach (var a in apps.Where(a => a.Include && a.Tier == Tier.D && a.Category is AppCategory.App or AppCategory.Runtime))
        {
            if (WindowsComponent().IsMatch(a.Name))
            {
                Leave(a, "Part of Windows; it comes back with Windows itself");
                n++;
                continue;
            }
            foreach (var r in Rules)
            {
                if (!r.Component.IsMatch(a.Name)) continue;
                var parent = apps.FirstOrDefault(p => p.Include && p.Tier is Tier.A or Tier.B or Tier.C && r.Parent.IsMatch(p.Name));
                if (parent is null) break;
                Leave(a, $"Installed by {r.ParentName}; it comes back when {parent.Name} reinstalls");
                n++;
                break;
            }
        }
        return n;
    }

    private static void Leave(AppEntry a, string why)
    {
        a.Include = false;
        a.Notes.Add(why);
        a.ExcludedReason = why;
    }
}
