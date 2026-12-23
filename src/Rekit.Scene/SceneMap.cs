namespace Rekit.Scene;

/// <summary>Turns Rekit's own steps and build parts into scene modules.</summary>
public static class SceneMap
{
    /// <summary>A restore step. <paramref name="phase"/> is the engine's phase name.</summary>
    public static SceneItem ForStep(string id, string title, string phase)
    {
        var name = Short(title);
        return phase switch
        {
            "Pre-flight" => new(id, "Drivers, network and winget", Crew.Drivers, Icons.Net),
            "Portable apps" => new(id, name, Crew.Portable, Icons.Usb),
            "User folders" => new(id, name, Crew.Folder, Folder(name)),
            "App configs" or "Windows settings" => new(id, name, Crew.Settings, Icons.Sliders),
            "NVIDIA settings" => new(id, name, Crew.Settings, Icons.Gpu),
            "Game libraries" => new(id, name, Crew.Folder, Icons.Gamepad),
            "Finish" => new(id, name, Crew.App, Icons.For(name)),
            _ => ForApp(id, name),
        };
    }

    public static SceneItem ForApp(string id, string name, bool store = false, bool portable = false, bool manual = false) =>
        new(id, name, manual ? Crew.You : portable ? Crew.Portable : store || IsStoreId(id) ? Crew.Store : Crew.App,
            portable ? Icons.Usb : Icons.For(name));

    public static SceneItem ForFolder(string id, string name) => new(id, name, Crew.Folder, Folder(name));

    /// <summary>Which crews a bundle part keeps busy. Empty: paperwork with nothing to carry.</summary>
    public static Crew[] CrewsFor(string part) => part switch
    {
        "Download recipe installers" => [Crew.App, Crew.Store],
        "Copy portable apps" => [Crew.Portable],
        "Copy user folders" => [Crew.Folder],
        "Capture Windows settings" or "Capture app configs" or "Capture NVIDIA settings" => [Crew.Settings],
        "Export drivers" => [Crew.Drivers],
        "Write the checklist" => [Crew.You],
        _ => [],
    };

    private static bool IsStoreId(string id)
    {
        var v = id[(id.LastIndexOf(':') + 1)..];
        return v.Length == 12 && v.All(char.IsLetterOrDigit);
    }

    private static string Short(string title)
    {
        foreach (var p in (string[])["Install ", "Copy back ", "Put back ", "Re-link ", "Restore ", "Apply "])
            if (title.StartsWith(p, StringComparison.Ordinal) && title.Length > p.Length) return char.ToUpperInvariant(title[p.Length]) + title[(p.Length + 1)..];
        return title;
    }

    private static string Folder(string name) =>
        name.Contains("Pictures") ? Icons.Picture
        : name.Contains("Videos") ? Icons.Film
        : name.Contains("Music") ? Icons.Music
        : name.Contains("Desktop") ? Icons.Screen
        : name.Contains("Downloads") ? Icons.Download
        : name.Contains("Saved Games") ? Icons.Gamepad
        : Icons.Document;
}
