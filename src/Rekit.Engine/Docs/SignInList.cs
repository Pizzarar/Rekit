using Rekit.Core.Manifest;
using Rekit.Engine.Bundle;
using Rekit.Engine.Priority;

namespace Rekit.Engine.Docs;

/// <summary>
/// "Sign back in": the order to log in again after a restore. Rekit never copies Chromium browsers' (Chrome, Edge,
/// Brave) or apps' saved logins and cookies, because Windows locks them to the old install (DPAPI and Chrome's
/// app-bound encryption); signing in again is the reliable route. Firefox can come back whole from the encrypted backup.
/// </summary>
public static class SignInList
{
    private sealed record Launcher(string Name, string[] Ids, string[] NameHints, string? LibraryKey, string Tip);

    private static readonly Launcher[] Launchers =
    [
        new("Epic Games Launcher", ["EpicGames.EpicGamesLauncher"], ["Epic Games Launcher"], "epic", "Epic may ask for a code from email or your authenticator."),
        new("Battle.net", ["Blizzard.BattleNet"], ["Battle.net"], "battlenet", "Have the Battle.net Authenticator app ready."),
        new("EA app", ["ElectronicArts.EADesktop"], ["EA app", "EA Desktop"], "ea", "EA sends a code by email or app."),
        new("Ubisoft Connect", ["Ubisoft.Connect"], ["Ubisoft Connect", "Uplay"], "ubisoft", "Ubisoft may ask for a 2-step code."),
        new("GOG Galaxy", ["GOG.Galaxy"], ["GOG Galaxy"], "gog", "Connect your other platforms again under Settings > Integrations if you used that."),
        new("RuneLite / Jagex Launcher", ["RuneLite.RuneLite", "Jagex.JagexLauncher"], ["RuneLite", "Jagex Launcher"], null, "Jagex accounts sign in through the Jagex Launcher, then pick RuneLite as the client."),
    ];

    private static bool Has(RekitManifest m, string[] ids, string[] names) =>
        m.Apps.Any(a => ids.Contains(a.Id, StringComparer.OrdinalIgnoreCase)
                        || names.Any(n => a.Name.Contains(n, StringComparison.OrdinalIgnoreCase)));

    public static List<string> Build(RekitManifest m, List<PriorityApp>? priority = null)
    {
        priority ??= PriorityList.Defaults();
        var ff = m.Bundle?.Firefox;
        var list = new List<string>();

        var bw = priority.FirstOrDefault(p => p.Id.Equals("Bitwarden.Bitwarden", StringComparison.OrdinalIgnoreCase));
        if (bw is not null || Has(m, ["Bitwarden.Bitwarden"], ["Bitwarden"]))
            list.Add("Bitwarden: sign in to the desktop app first (master password, then your two-step code). Then add the Bitwarden extension to each browser from its own extension store and sign in there too. Every other login below comes out of Bitwarden.");

        var browsers = new List<string>();
        if (Has(m, ["Google.Chrome"], ["Google Chrome"]))
            browsers.Add("Chrome: sign in with your Google account and turn on sync (bookmarks, passwords, extensions, open tabs).");
        if (Has(m, ["Microsoft.Edge"], ["Microsoft Edge"]) || browsers.Count == 0 && ff is null)
            browsers.Add("Edge: sign in with your Microsoft account and turn on sync.");
        if (Has(m, ["Brave.Brave"], ["Brave"]))
            browsers.Add("Brave: Settings > Sync > 'I have a Sync Code' and enter the code from another device (or start a new chain).");
        if (ff is not null)
            browsers.Add($"Firefox: your profile '{ff.ProfileName}' came back from the encrypted backup, so you should still be signed in to most sites. Check you're signed in to your Mozilla account (menu > Sync); sign in there if not.");
        else if (Has(m, ["Mozilla.Firefox"], ["Mozilla Firefox"]))
            browsers.Add("Firefox: sign in to your Mozilla account (menu > Sign in to sync) to bring back bookmarks, passwords and tabs.");
        list.AddRange(browsers);

        list.Add("Steam: sign in and approve it in the Steam Mobile app (Steam Guard). Your games on other drives show up as installed; if any say 'Install', point it at the same drive and Steam checks the files instead of downloading.");

        if (Has(m, ["Discord.Discord", "Discord.Discord.PTB", "Discord.Discord.Canary"], ["Discord"]))
            list.Add("Discord: sign in, or use 'Log in with QR code' from the Discord phone app (quickest).");

        foreach (var l in Launchers)
            if (Has(m, l.Ids, l.NameHints) || (l.LibraryKey is not null && m.Libraries.Any(x => x.Launcher == l.LibraryKey)))
                list.Add($"{l.Name}: sign in. {l.Tip}");

        foreach (var p in priority.Where(p => p.Note is not null && !p.Id.Equals("Bitwarden.Bitwarden", StringComparison.OrdinalIgnoreCase)))
            list.Add($"{p.Name}: {p.Note}");
        return list;
    }

    public const string Why = "Rekit doesn't copy saved logins or cookies from Chrome, Edge, Brave, Discord or other apps: Windows locks them to the old install, so they wouldn't open on the new one. Signing in again, in this order, is the quick route.";
}
