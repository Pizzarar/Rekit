namespace Rekit.Scene;

public readonly record struct Pose(double Time, int N = 0, double Walk = 0, int Facing = 1, bool Carry = false, bool Hello = false, bool Work = false, bool Asleep = false, bool Night = false, double Longer = 0, double Lean = 0, bool Tool = true);

/// <summary>The crew: round bodies on long legs, a hard hat, no arms. Tools float beside them.</summary>
public static class Crews
{
    private static (double W, double H, double Leg) Build(Crew c) => c switch
    {
        Crew.Drivers => (5, 6, 13.5),
        Crew.App => (7, 5, 13),
        Crew.Store => (6, 6, 13.5),
        Crew.Folder => (8, 5, 14),
        Crew.Portable => (5, 4, 11),
        Crew.Settings => (6, 5, 13),
        _ => (6, 7, 14),
    };

    private static double BodyW(Crew c) => Build(c).W * 1.55 + 3.4;
    private static double BodyH(Crew c) => Build(c).H * 1.75 + 1.5;

    /// <summary>Feet to the top of the hard hat, where a carried module rests.</summary>
    public static double Height(Crew c) => Build(c).Leg + BodyH(c) + BodyW(c) * .41 - 1.4;

    /// <summary>Draws one worker standing at x, y.</summary>
    public static void Draw(ICanvas c, Crew crew, double x, double y, double scale, Pose o)
    {
        var col = Looks.CrewColor(crew);
        if (o.Night && crew == Crew.You) col = "#8292a0"; // its dark grey would vanish against the wall at night
        double w = BodyW(crew), h = BodyH(crew), st = o.Walk != 0 ? Math.Sin(o.Walk) : 0, co = o.Walk != 0 ? Math.Cos(o.Walk) : 0;
        var leg = o.Asleep ? 1 : Build(crew).Leg - (o.Carry ? 0 : Math.Abs(st) * .9) + o.Longer;
        double t = -leg - h, time = o.Time + o.N;
        c.Move(x, y);
        c.Scale(scale * o.Facing, scale);
        c.Oval("#00000044", 0, .3, w * .62, 2.4);

        if (!o.Asleep)
            for (var q = -1; q <= 1; q += 2)
            {
                double sx = q * w * .2, hx = sx + o.Lean, fx = sx + st * q * (o.Carry ? 3 : 5), up = o.Walk != 0 ? Math.Max(0, co * q) * 3 : 0, fy = -1.3 - up;
                double l = (leg + .4) / 2, dx = fx - hx, dy = fy + leg + 1, d = Math.Min(Math.Sqrt(dx * dx + dy * dy), l * 2 - .02);
                var bend = Math.Min(Math.Sqrt(Math.Max(0, l * l - d * d / 4)), 3.2);
                c.Stroke(col.Shade(q < 0 ? -.48 : -.24), 2.3, new Outline().M(hx, -leg - 1).Q((hx + fx) / 2 + bend, (fy - leg - 1) / 2, fx, fy));
                c.Box(q < 0 ? "#1a1e22" : "#2b3137", fx - 1.7, fy - .9, 5, 2.2, 1.1);
            }

        c.Move(o.Lean, 0);
        if (crew == Crew.Portable) c.Box("#39434b", -w / 2 - 2.4, t + 3, 4, h * .5, 1);
        var body = new Outline().M(-w * .36, t + 1)
            .C(-w * .42, t + h * .4, -w * .52, t + h * .5, -w * .5, t + h * .72)
            .C(-w * .48, t + h * 1.08, w * .48, t + h * 1.08, w * .5, t + h * .72)
            .C(w * .52, t + h * .5, w * .42, t + h * .4, w * .36, t + 1).Z();
        c.Fill(col, body);
        c.ClipTo(body);
        c.Oval("#00000030", -w * .52, t + h * .5, w * .3, h * .7);
        c.Box("#f3f5f2", -w, t + h * .66, w * 2, 1.7);
        c.Pop();

        var shut = o.Asleep || time * .7 % 5 < .12;
        Ink eye = crew == Crew.You ? "#f3f5f2" : "#14181c";
        c.Oval(eye, w * .02, t + h * .27, 1, shut ? .3 : 1.1);
        c.Oval(eye, w * .26, t + h * .27, 1, shut ? .3 : 1.1);

        Hat(c, crew, t + .8 + (o.Hello ? -2.5 - Math.Abs(Math.Sin(time * 8)) * 1.5 : 0), w * .98, o);
        if (o.Tool && !o.Carry && !o.Asleep) Tool(c, crew, w / 2 + 1.8, t + h * .78 + Math.Sin(time * 1.8) * .4, o);
        c.Pop(3);
    }

    private static void Hat(ICanvas c, Crew crew, double y, double w, Pose o)
    {
        Ink col = crew == Crew.You ? "#f5f6f7" : "#f6bd1e";
        double r = w / 2, h = w * .42, k = .5523;
        var dome = new Outline().M(-r, y).C(-r, y - h * k, -r * k, y - h, 0, y - h).C(r * k, y - h, r, y - h * k, r, y).Z();
        c.Fill(col, dome);
        c.ClipTo(dome);
        c.Box("#0000002b", -r, y - h, r * .7, h);
        c.Pop();
        c.Box(col.Shade(.35), -w * .07, y - w * .46, w * .16, w * .44, .6);
        c.Box(col.Shade(-.2), -w * .56, y - .8, w * 1.24, 1.7, .8);
        if (!o.Night || o.Asleep) return;
        c.Glow("#fff6d880", w * .36, y - w * .2, 11);
        c.Box("#fff6d8", w * .28, y - w * .28, 2, 2, 1);
    }

    private static void Tool(ICanvas c, Crew crew, double x, double y, Pose o)
    {
        if (o.Work)
        {
            var a = Math.Sin(o.Time * 8 + o.N) > 0 ? 1.5 : 0;
            c.Box("#aeb7be", x - 1, y - 4 + a, 5, 1.5, .5);
            if (a > 0) c.Box("#fff0c0", x + 4.5, y - 4.5 + a, 2, 2);
            return;
        }
        switch (crew)
        {
            case Crew.Settings: // wrench
                c.Box("#aeb7be", x, y - 7, 1.7, 8, .6);
                c.Box("#aeb7be", x - 1.2, y - 9, 4, 2.4, .8);
                break;
            case Crew.You: // tablet
                c.Box("#1b1f23", x - .5, y - 6, 5, 7.4, .8);
                c.Box("#bfe6ee", x + .4, y - 5, 3.2, 5, .3);
                break;
            case Crew.Drivers: // tester
                c.Box("#f6bd1e", x - .3, y - 6, 4, 6.6, .9);
                c.Box("#1b1f23", x + .5, y - 5.2, 2.4, 2, .3);
                c.Box("#b5321f", x + 1, y - 2, 1.4, 1.4, .7);
                break;
            case Crew.Store: // parcel
                c.Box("#c4935a", x - .3, y - 4.6, 5.4, 5, .5);
                c.Box("#e9cfa4", x + 1.8, y - 4.6, 1.3, 5);
                break;
            case Crew.Folder: // folder
                c.Box("#d9a441", x - .3, y - 5.2, 2.8, 2, .5);
                c.Box("#f0bf5e", x - .3, y - 4.2, 6, 4.4, .6);
                break;
            case Crew.App: // toolbox
                c.Box("#b5321f", x - .5, y - 2, 6, 4, .7);
                c.Box("#23282d", x + 1.4, y - 3.2, 2.2, 1.1);
                break;
        }
    }
}
