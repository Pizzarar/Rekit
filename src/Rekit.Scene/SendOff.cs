namespace Rekit.Scene;

/// <summary>
/// The bundle is packed, or the PC is rebuilt: the site manager walks up to it, grows on its legs until it looks over the
/// top, and gives the lid a slap with its clipboard.
/// </summary>
internal sealed class SendOff(string words, bool pc)
{
    /// <summary>The PC gets the slap, from its right side; otherwise the drive, from its left.</summary>
    public bool Pc => pc;
    public const double Grown = 1.5, Raised = 2, Hit = 2.1, Lifted = 3.2, Shrunk = 4.2;

    public string Words => words;
    /// <summary>Seconds since it took its place; below zero while it still waits or walks.</summary>
    public double T = -1;
    /// <summary>How long somebody has been looking at the window without a break.</summary>
    public double Seen;
    public bool There => T >= 0;
    public bool Over => T >= Shrunk;

    /// <summary>0 is its own height, 1 is level with the lid. Dips first, then shoots a little too far.</summary>
    public double Reach => T switch
    {
        < 0 => 0,
        < .3 => -.035 * Math.Sin(T / .3 * Math.PI),
        < Grown => Spring((T - .3) / (Grown - .3)),
        < Lifted => 1,
        < Shrunk => 1 - Ease((T - Lifted) / (Shrunk - Lifted)),
        _ => 0,
    };

    /// <summary>Clipboard: 0 is at its side, 1 is raised to strike.</summary>
    public double Raise => T < Grown ? 0 : T < Raised ? Ease((T - Grown) / (Raised - Grown)) : T < Hit ? 1 - Down : 0;
    /// <summary>Clipboard: 1 is flat on the lid.</summary>
    public double Down => T < Raised ? 0 : T < Hit ? Math.Pow((T - Raised) / (Hit - Raised), 2) : T < Lifted - .5 ? 1 : T < Lifted ? 1 - Ease((T - Lifted + .5) / .5) : 0;
    /// <summary>How far the slap pushes it down, 1 to 0 with a wobble.</summary>
    public double Dent => T < Hit ? 0 : Math.Exp(-(T - Hit) * 7) * Math.Cos((T - Hit) * 26);

    /// <summary>The crew on the roof gets thrown up a little.</summary>
    public double Toss => T < Hit || T > Hit + .45 ? 0 : Math.Sin((T - Hit) / .45 * Math.PI);

    private static double Ease(double k) => k * k * (3 - 2 * k);
    private static double Spring(double k) { var q = k - 1; return 1 + 2.2 * q * q * q + 1.2 * q * q; }
}
