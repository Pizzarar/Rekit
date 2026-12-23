namespace Rekit.Scene;

/// <summary>Line icons on a 24 x 24 grid. Generic shapes, no real logos.</summary>
public static class Icons
{
    public const string Net = "M 2 9 a 15 15 0 0 1 20 0 M 5 12.5 a 10 10 0 0 1 14 0 M 8.5 16 a 5 5 0 0 1 7 0 M 12 19.5 h 0.01";
    public const string Bolt = "M 13 2 4 14 h 7 l -1 8 9 -12 h -7 z";
    public const string Gamepad = "M 6 12 h 4 M 8 10 v 4 M 15 13 h 0.01 M 18 11 h 0.01 M 17.3 5 H 6.7 a 4 4 0 0 0 -4 3.6 C 2.6 9.4 2 14.5 2 16 a 3 3 0 0 0 3 3 c 1 0 1.5 -0.5 2 -1 l 1.4 -1.4 a 2 2 0 0 1 1.4 -0.6 h 4.4 a 2 2 0 0 1 1.4 0.6 L 17 18 c 0.5 0.5 1 1 2 1 a 3 3 0 0 0 3 -3 c 0 -1.5 -0.6 -6.6 -0.7 -7.4 A 4 4 0 0 0 17.3 5 z";
    public const string Shield = "M 12 22 s 8 -4 8 -10 V 5 l -8 -3 -8 3 v 7 c 0 6 8 10 8 10 z";
    public const string Code = "M 8 7 l -5 5 5 5 M 16 7 l 5 5 -5 5";
    public const string Globe = "M 12 3 a 9 9 0 1 0 0 18 9 9 0 0 0 0 -18 z M 3 12 h 18 M 12 3 c 3 3 3 15 0 18 M 12 3 c -3 3 -3 15 0 18";
    public const string Chat = "M 21 12 a 8 8 0 0 1 -11.6 7.2 L 4 21 l 1.8 -5 A 8 8 0 1 1 21 12 z";
    public const string Record = "M 12 3 a 9 9 0 1 0 0 18 9 9 0 0 0 0 -18 z M 12 9 a 3 3 0 1 0 0 6 3 3 0 0 0 0 -6 z";
    public const string Play = "M 7 4 l 13 8 -13 8 z";
    public const string Archive = "M 4 7 h 16 v 13 H 4 z M 3 3 h 18 v 4 H 3 z M 10 11 h 4";
    public const string Document = "M 6 2 h 9 l 4 4 v 16 H 6 z M 9 11 h 7 M 9 15 h 7";
    public const string Find = "M 11 4 a 7 7 0 1 0 0 14 7 7 0 0 0 0 -14 z M 16 16 l 5 5";
    public const string Merge = "M 6 3 v 18 M 6 8 c 0 6 12 2 12 9 M 15 14 l 3 3 3 -3";
    public const string Wrench = "M 14.7 6.3 a 1 1 0 0 0 0 1.4 l 1.6 1.6 a 1 1 0 0 0 1.4 0 l 3.8 -3.8 a 6 6 0 0 1 -8 8 l -6.9 6.9 a 2.1 2.1 0 0 1 -3 -3 l 6.9 -6.9 a 6 6 0 0 1 8 -8 z";
    public const string Cube = "M 12 2 l 9 5 v 10 l -9 5 -9 -5 V 7 z M 3 7 l 9 5 9 -5 M 12 12 v 10";
    public const string Usb = "M 9 9 V 3 h 6 v 6 M 7 9 h 10 v 7 a 5 5 0 0 1 -10 0 z M 12 21 v 2";
    public const string Picture = "M 3 4 h 18 v 16 H 3 z M 3 16 l 5 -5 5 5 3 -3 5 5 M 15 9 h 0.01";
    public const string Film = "M 3 4 h 18 v 16 H 3 z M 8 4 v 16 M 16 4 v 16 M 3 12 h 18";
    public const string Screen = "M 3 4 h 18 v 12 H 3 z M 12 16 v 4 M 8 20 h 8";
    public const string Music = "M 9 18 V 5 l 11 -2 v 13 M 9 18 a 3 3 0 1 1 -6 0 3 3 0 0 1 6 0 z M 20 16 a 3 3 0 1 1 -6 0 3 3 0 0 1 6 0 z";
    public const string Download = "M 12 3 v 12 M 7 10 l 5 5 5 -5 M 4 20 h 16";
    public const string Sliders = "M 4 7 h 10 M 18 7 h 2 M 4 17 h 2 M 10 17 h 10 M 16 5 v 4 M 8 15 v 4";
    public const string Gpu = "M 3 6 h 18 v 10 H 3 z M 9 8.5 a 2.5 2.5 0 1 0 0 5 2.5 2.5 0 0 0 0 -5 z M 16 8.5 a 2.5 2.5 0 1 0 0 5 2.5 2.5 0 0 0 0 -5 M 6 16 v 3 M 11 16 v 3";
    public const string Scissors = "M 6 9 a 3 3 0 1 0 0 -6 3 3 0 0 0 0 6 z M 6 21 a 3 3 0 1 0 0 -6 3 3 0 0 0 0 6 z M 8.5 8 L 20 20 M 8.5 16 L 20 4";

    private static readonly (string[] Words, string Icon)[] ByName =
    [
        (["steam", "epic", "gog", "battle.net", "ubisoft", "ea app", "xbox", "minecraft", "game", "itch", "playnite"], Gamepad),
        (["bitwarden", "keepass", "1password", "vpn", "wireguard", "tailscale", "malware", "security", "proton"], Shield),
        (["runtime", "redistributable", "visual c++", ".net", "java", "jdk", "python", "node", "git", "visual studio", "code", "sdk", "powershell", "terminal"], Code),
        (["firefox", "chrome", "edge", "brave", "browser", "opera", "vivaldi"], Globe),
        (["discord", "slack", "teams", "telegram", "signal", "whatsapp", "zoom", "element"], Chat),
        (["obs", "record", "audacity", "sharex", "greenshot"], Record),
        (["vlc", "mpv", "player", "plex", "jellyfin", "handbrake", "media", "video"], Film),
        (["spotify", "music", "foobar", "itunes", "sound", "audio"], Music),
        (["7-zip", "winrar", "peazip", "zip"], Archive),
        (["nvidia", "geforce", "radeon", "amd", "afterburner", "gpu", "graphics"], Gpu),
        (["everything", "search", "wiztree", "windirstat"], Find),
        (["merge", "diff", "compare"], Merge),
        (["notepad", "word", "office", "pdf", "acrobat", "obsidian", "notion", "document", "libreoffice"], Document),
        (["paint", "gimp", "photo", "blender", "krita", "inkscape", "picture", "irfanview"], Picture),
        (["torrent", "download"], Download),
        (["tool", "sysinternals", "powertoys", "utility", "hwinfo", "cpu-z", "crystal", "rufus", "driver"], Wrench),
    ];

    /// <summary>A fitting icon for an app or folder name, or the plain cube.</summary>
    public static string For(string name)
    {
        foreach (var (words, icon) in ByName)
            if (words.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase))) return icon;
        return Cube;
    }
}
