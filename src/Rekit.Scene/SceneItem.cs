namespace Rekit.Scene;

/// <summary>Who carries it. One colour and one tool each.</summary>
public enum Crew { Drivers, App, Store, Folder, Portable, Settings, You }

/// <summary>Where a module is. Everything except Air and Held is a place it can stay.</summary>
public enum Spot { InPc, Desk, Held, Air, OnDrive, Failed, YourJob, Waiting, Gone }

/// <summary>How a carried module ends up.</summary>
public enum Result { Placed, Failed, YourJob, Waiting }

/// <summary>One app, folder or setting, shown as a small hardware module.</summary>
public sealed class SceneItem(string id, string name, Crew crew, string icon)
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    public Crew Crew { get; } = crew;
    public string Icon { get; } = icon;
    public Ink Color { get; } = Looks.ModuleColor(name, crew);
    /// <summary>False: ticked off, so it stays behind.</summary>
    public bool On { get; set; } = true;

    public Spot Spot { get; internal set; }
    public int Index { get; internal set; }
    internal double X, Y, Size;
    internal int DeskSlot = -1;
    internal Flight? Fly;
    internal Job? Job;
}

internal sealed class Flight(double x0, double y0, double s0, double x1, double y1, double s1, Spot then, double seconds)
{
    public readonly double X0 = x0, Y0 = y0, S0 = s0, X1 = x1, Y1 = y1, S1 = s1, Seconds = seconds;
    public readonly Spot Then = then;
    public double T;
}

internal sealed class Job
{
    public required SceneItem Item;
    public List<Bit> Team = new();
    public double X, Y;
    public int Lane;
    public bool Carrying, Arrived;
    /// <summary>Set once the real work reports back. Until then the team waits at the door.</summary>
    public Result? Result;
}

/// <summary>One worker.</summary>
internal sealed class Bit
{
    public int N;
    public Crew Crew;
    public double X, Y, Tx, Ty, Phase, Rest, Hello;
    public double Ox, Oy;
    public bool Moving;
    public int Facing = 1;
    public Job? Job;
}

public static class Looks
{
    private static readonly string[] Palette =
        ["#1f3f66", "#1b62d1", "#6f4bb2", "#e8602c", "#5865d8", "#5a4a86", "#ee7d16", "#8a6d1d", "#5f9e2f", "#d9731a", "#0f7a8a", "#4c8a34", "#1f9254", "#a33bbf", "#b8405e"];

    public static Ink CrewColor(Crew c) => c switch
    {
        Crew.Drivers => "#3b8ae6",
        Crew.App => "#1fa595",
        Crew.Store => "#6fae35",
        Crew.Folder => "#8462d6",
        Crew.Portable => "#d9649a",
        Crew.Settings => "#dd5240",
        _ => "#4d5963",
    };

    /// <summary>The same app gets the same colour every time (string.GetHashCode changes between runs).</summary>
    internal static Ink ModuleColor(string name, Crew crew)
    {
        if (crew == Crew.Folder) return "#4d5a66";
        if (crew == Crew.Settings) return "#5b6b77";
        var h = 2166136261u;
        foreach (var ch in name.ToLowerInvariant()) h = (h ^ ch) * 16777619u;
        return Palette[h % (uint)Palette.Length];
    }
}
