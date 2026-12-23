namespace Rekit.Scene;

/// <summary>Draws the desk, the PC, the bundle drive, the monitor and the crew. Reads the model, never changes it.</summary>
public static class ScenePainter
{
    private const string Orange = "#ff6a13", Amber = "#ffb27a", Dark = "#23282d", Red = "#ff5a45", Green = "#6fdc9a";

    // ---- The parts that never move (cache these until LayoutVersion or Night changes) ------------

    public static void Background(ICanvas c, SceneModel m)
    {
        if (m.Width <= 0) return;
        c.Scale(m.Zoom, m.Zoom);
        var night = m.Night;
        double w = m.Width, h = m.Height, gy = m.DeskY;
        var rnd = new Random(11);
        c.Shade(night ? "#23262b" : "#d9d5cc", night ? "#2e3238" : "#ebe8e1", 0, 0, w, gy + 1);

        // pegboard with tools
        double bx = m.Pc.X + m.Pc.W * .55, bw = m.Drive.X + m.Drive.W * .5 - bx, by = Math.Max(16, m.Screen.Y - 34), bh = gy - by - 16;
        c.Box(night ? "#383d44" : "#c9c4b8", bx, by, bw, bh, 8);
        for (var x = bx + 16; x < bx + bw - 8; x += 22)
            for (var y = by + 16; y < by + bh - 8; y += 22) c.Oval(night ? "#25292e" : "#a9a395", x, y, 2.2, 2.2);
        double right = m.Drive.X - m.Screen.Right, rx = (m.Screen.Right + m.Drive.X) / 2, lx = (m.Pc.Right + 48 * m.U + m.Screen.X) / 2;
        if (right > 200)
        {
            var hx = rx - 34;
            c.Stroke("#22272c", 9, new Outline().M(hx - 32, by + 66).C(hx - 32, by + 22, hx + 32, by + 22, hx + 32, by + 66));
            c.Box("#22272c", hx - 43, by + 60, 20, 38, 9);
            c.Box("#22272c", hx + 23, by + 60, 20, 38, 9);
            c.Box(Orange, hx - 28, by + 64, 6, 30, 3);
            c.Box(Orange, hx + 22, by + 64, 6, 30, 3);
            foreach (var (k, i) in new[] { Orange, "#2b7fc4", "#2b3138" }.Select((k, i) => (k, i)))
            {
                c.Box(k, hx + 65 + i * 20, by + 38, 10, 34, 4);
                c.Box("#9aa3aa", hx + 68.4 + i * 20, by + 72, 3.2, 38);
            }
        }
        if (m.Screen.X - m.Pc.Right > 170)
            foreach (var r in new[] { 17.0, 22, 27 }) c.Ring(Orange, 4.5, lx + 6, by + 62, r);

        // desk
        c.Shade(night ? "#5a4332" : "#cfa67a", night ? "#3a2a1f" : "#b58756", 0, gy, w, h - gy);
        c.Box(night ? "#7a5c45" : "#e6c49b", 0, gy, w, 3);
        for (var i = 0; i < 30; i++)
        {
            double y = gy + 8 + rnd.NextDouble() * (h - gy - 8), x = rnd.NextDouble() * w * .85;
            c.Stroke("#00000012", 1.5, new Outline().M(x, y).C(x + 80, y + 3, x + 190, y - 3, x + 260 + rnd.NextDouble() * 240, y));
        }
        // cable from the drive to the PC, along the back of the desk
        c.Stroke("#1d2126", 5, new Outline().M(m.Pc.Right - 6, gy + 4).C(m.Pc.Right + 60, gy + 26, m.Screen.X, gy - 6, w / 2, gy + 8).C(m.Screen.Right, gy + 22, m.Drive.X - 50, gy - 6, m.Drive.X + 6, gy + 8));

        double kw = Math.Min(300, m.Screen.W * .8), kx = m.Screen.X + m.Screen.W / 2 - kw / 2;
        c.Box("#00000033", kx + 3, gy + 12, kw, 30, 6);
        c.Box(Dark, kx, gy + 9, kw, 29, 6);
        for (var r = 0; r < 4; r++)
            for (var i = 0; i < 16; i++)
                c.Box(r == 0 && i == 0 ? Orange : "#4b545c", kx + 6 + i * (kw - 12) / 16, gy + 13 + r * 6, (kw - 12) / 16 - 2, 4.6, 1.4);
        c.Oval(Dark, kx + kw + 26, gy + 26, 12, 9);
        c.Box(Orange, kx + kw + 25, gy + 18, 2.5, 6);

        // work mat with hazard edges
        var mat = m.Mat;
        c.Box("#00000033", mat.X + 3, mat.Y + 4, mat.W, mat.H, 7);
        c.Box(night ? "#22302f" : "#2f4644", mat.X, mat.Y, mat.W, mat.H, 7);
        c.Clip(mat.X + 8, mat.Y + 8, mat.W - 16, mat.H - 16, 3);
        for (var i = 0; i * 18 < mat.W; i++) c.Box(i % 4 == 0 ? "#ffffff26" : "#ffffff10", mat.X + 8 + i * 18, mat.Y, 1, mat.H);
        for (var i = 0; i * 18 < mat.H; i++) c.Box(i % 4 == 0 ? "#ffffff26" : "#ffffff10", mat.X, mat.Y + 8 + i * 18, mat.W, 1);
        c.Pop();
        c.BoxEdge("#ffffff3a", 1, mat.X + 8, mat.Y + 8, mat.W - 16, mat.H - 16, 3);
        foreach (var y in new[] { mat.Y, mat.Bottom - 6 })
        {
            c.Clip(mat.X, y, mat.W, 6, 3);
            c.Box(Orange, mat.X, y, mat.W, 6);
            for (var x = mat.X - 10; x < mat.Right; x += 20) c.Fill("#1b1f23", new Outline().M(x, y + 6).L(x + 8, y).L(x + 18, y).L(x + 10, y + 6).Z());
            c.Pop();
        }

        // screwdriver and a tray of screws
        double sx = m.Drive.X + 20, sy = h - 44;
        c.Box("#00000033", sx + 3, sy - 9, 150, 20, 8);
        c.Box(Orange, sx, sy - 13, 66, 20, 8);
        c.Box(Dark, sx + 14, sy - 13, 8, 20);
        c.Box(Dark, sx + 30, sy - 13, 8, 20);
        c.Box("#aeb7be", sx + 66, sy - 6, 80, 6);
        c.Box(Dark, m.Pc.X + 24, h - 72, 96, 44, 7);
        for (var i = 0; i < 13; i++)
        {
            double x = m.Pc.X + 36 + rnd.NextDouble() * 72, y = h - 63 + rnd.NextDouble() * 26;
            c.Oval("#b8c1c8", x, y, 4, 4);
            c.Stroke("#59636b", 1.2, new Outline().M(x - 2, y - 1).L(x + 2, y + 1));
        }
        if (night) c.Glow("#cfeaf52e", m.Screen.X + m.Screen.W / 2, m.Screen.Y + m.Screen.H / 2, m.Screen.W);
        c.Pop();
    }

    // ---- One frame ------------------------------------------------------------------------------

    public static void Frame(ICanvas c, SceneModel m)
    {
        if (m.Width <= 0) return;
        c.Scale(m.Zoom, m.Zoom);
        Monitor(c, m);
        Dented(c, m, true, () =>
        {
            Tower(c, m);
            if (m.Stage == Stage.Done) Lodgers(c, m);
        });
        Dented(c, m, false, () => DriveBox(c, m));
        if (m.Stage != Stage.Done) Scaffold(c, m);

        var asleep = m.Stage == Stage.Restarting;
        var draw = new List<(double Y, Action Do)>();
        foreach (var i in m.Items)
        {
            if (i.Size <= 0) continue;
            if (i.Spot == Spot.Air) { if (i.Fly is { T: > 0 } || i.Fly is { S0: > 0 }) draw.Add((i.Y, () => Module(c, i, i.X, i.Y, i.Size))); }
            else if (SceneModel.OnDesk(i.Spot)) draw.Add((i.Y, () => OnDesk(c, m, i)));
        }
        foreach (var b in m.Bits)
        {
            if (m.Stage == Stage.Done && b.N % 2 == 0 && b.Crew != Crew.You) continue; // half of them have moved in
            if (b.Crew == Crew.You && m.SendOff is { There: true } bye) { draw.Add((b.Y, () => Slap(c, m, b, bye))); continue; }
            var pose = new Pose(m.Time, b.N, b.Moving ? b.Phase : 0, b.Facing, b.Job?.Carrying == true, b.Hello > 0, false, asleep, m.Night);
            draw.Add((b.Y, () => Crews.Draw(c, b.Crew, b.X, b.Y, SceneModel.BitScale, pose)));
        }
        foreach (var j in m.Jobs)
            if (j.Carrying) draw.Add((j.Y + .5, () => Module(c, j.Item, j.X, j.Y - Crews.Height(j.Item.Crew) * SceneModel.BitScale + Math.Sin(m.Time * 9) * .4, SceneModel.HeldSize)));
        foreach (var (_, act) in draw.OrderBy(d => d.Y)) act();
        foreach (var i in m.Items) if (SceneModel.OnDesk(i.Spot) && i.Size > 0) Label(c, m, i); // over the crew, so they stay readable

        foreach (var p in m.Sparks) c.Box(p.Color.Fade(Math.Clamp(p.Life * 2.5, 0, 1)), p.X - p.R, p.Y - p.R, p.R * 2, p.R * 2);

        if (m.SendOff is { T: > SendOff.Hit } said) Tag(c, m, m.Lid(said).Box.X + m.Lid(said).Box.W * .5, m.Lid(said).Box.Y + 26, said.Words, "#1f7a49");

        var hidden = m.NotShown + m.Items.Count(i => SceneModel.OnDesk(i.Spot) && i.Size <= 0);
        if (hidden > 0) Tag(c, m, m.Mat.Right - 60, m.Mat.Bottom - 2, $"+{hidden} more", "#4b545c");
        if (m.Hover is { Size: > 0 } hv && hv.Spot is not (Spot.Air or Spot.Held)) Tag(c, m, hv.X, hv.Y - hv.Size - 14, hv.Name, "#15191c");
        c.Pop();
    }

    /// <summary>Text never gets smaller than 11 pixels, however small the picture is.</summary>
    private static double Readable(SceneModel m, double size) => Math.Max(size, 11 / .92 / m.Zoom);

    private static void Tag(ICanvas c, SceneModel m, double x, double y, string text, Ink fill)
    {
        if (text.Length > 60) text = text[..57] + "...";
        var size = Readable(m, 13);
        var w = c.Measure(text, Face.Label, size) + 14;
        x = Math.Clamp(x, w / 2 + 4, Math.Max(w / 2 + 4, m.Width - w / 2 - 4));
        y = Math.Max(14, y);
        c.Box(fill, x - w / 2, y - size * .85, w, size * 1.7, 4);
        c.Text(text, Face.Label, size, "#ffffff", x, y, Side.Center);
    }

    private static void OnDesk(ICanvas c, SceneModel m, SceneItem i)
    {
        c.Oval("#00000055", i.X + 2, i.Y, i.Size * .55, 4);
        if (!i.On) c.Opacity(.42);
        Module(c, i, i.X, i.Y, i.Size);
        if (!i.On) c.Pop();
        if (i.Spot == Spot.Failed) c.BoxEdge("#ff4a33", 3, i.X - 22, i.Y - 42, 42, 42, 5);
    }

    private static void Label(ICanvas c, SceneModel m, SceneItem i)
    {
        var up = i.DeskSlot % 2 * 20; // neighbours at two heights, so the labels don't cover each other
        switch (i.Spot)
        {
            case Spot.Failed:
                Tag(c, m, i.X, i.Y - 54 - up, "failed", "#c22c1a");
                break;
            case Spot.YourJob: Tag(c, m, i.X, i.Y - 54 - up, "your job", "#7a4bc0"); break;
            case Spot.Waiting: Tag(c, m, i.X, i.Y - 54 - up, "waiting", "#8a5a00"); break;
            default: if (!i.On) Tag(c, m, i.X, i.Y - 6, "stays", "#4b545c"); break;
        }
    }

    /// <summary>A hardware module: a circuit board for drivers, a metal drive for folders, a dark cartridge for the rest.</summary>
    private static void Module(ICanvas c, SceneItem i, double x, double y, double s)
    {
        bool drv = i.Crew == Crew.Drivers, metal = i.Crew == Crew.Folder;
        var h = s * 1.02;
        Ink b = drv ? "#1c6b50" : metal ? "#b9bfc4" : "#2a3036";
        c.Move(x, y);
        if (s > 14)
            for (var k = 0; k < 7; k++) if (k != 2) c.Box("#d8a53c", -s * .33 + k * s * .1, -s * .1, s * .06, s * .1);
        c.Box(b.Shade(-.45), -s * .42, -h, s * .92, h * .92, s * .08);
        c.Box(b, -s * .48, -h, s * .92, h * .92, s * .08);
        if (s > 24)
        {
            c.Box("#ffffff38", -s * .4, -h + s * .02, s * .76, s * .03);
            if (drv) foreach (var q in new[] { -.3, -.1, .1, .3 }) c.Box("#7fd0a8", s * q - s * .03, -h * .98, s * .025, h * .86);
            c.Oval(metal ? "#6b747b" : "#8d99a2", -s * .39, -h * .15, s * .03, s * .03);
            c.Oval(metal ? "#6b747b" : "#8d99a2", s * .35, -h * .15, s * .03, s * .03);
        }
        c.Box(drv ? "#171c20" : i.Color, -s * .37, -h * .88, s * .7, h * .68, s * .05);
        if (s > 11)
        {
            var q = s * .52 / 24;
            c.Move(-s * .02 - 12 * q, -h * .54 - 12 * q);
            c.Scale(q, q);
            c.Icon(i.Icon, "#ffffff", 2.2);
            c.Pop(2);
        }
        c.Pop();
    }

    private static void Fan(ICanvas c, double x, double y, double r, Ink col, bool on, double time)
    {
        c.Oval("#14181c", x, y, r, r);
        c.Ring(on ? col : "#454d54", r * .16, x, y, r * .86);
        c.Move(x, y);
        c.Turn(on ? time * 344 % 360 : 17);
        for (var i = 0; i < 7; i++)
        {
            c.Turn(i * 360 / 7.0);
            c.Fill("#56616a", new Outline().M(0, -r * .1).C(r * .3, -r * .3, r * .34, -r * .6, r * .1, -r * .76).C(-r * .06, -r * .6, -r * .12, -r * .3, 0, -r * .1).Z());
            c.Pop();
        }
        c.Pop(2);
        c.Oval("#2a3036", x, y, r * .22, r * .22);
    }

    private static Ink Rainbow(double hue)
    {
        double F(double n) { var k = (n + hue / 30) % 12; return .62 - .323 * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1)); }
        uint B(double v) => (uint)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return new Ink(0xFF000000 | (B(F(0)) << 16) | (B(F(8)) << 8) | B(F(4)));
    }

    private static void Tower(ICanvas c, SceneModel m)
    {
        var (p, g) = (m.Pc, m.Board);
        var on = m.Stage != Stage.Restarting;
        var led = m.Stage == Stage.Done && !m.Trouble ? Rainbow(m.Time * 60 % 360) : m.PcLabelBad ? Red : (Ink)Amber;
        c.Oval("#00000044", p.X + p.W / 2, p.Bottom + 4, p.W * .56, 10);
        foreach (var k in new[] { .08, .8 }) c.Box("#15191d", p.X + p.W * k, p.Bottom - 4, p.W * .12, 9, 2);
        c.Box("#2b3137", p.X, p.Y, p.W, p.H, 11);
        c.Box("#3a424a", p.X + 6, p.Y, p.W - 12, 6, 3);

        // the board behind the glass
        c.Box("#10201f", g.X, g.Y, g.W, g.H, 6);
        c.Clip(g.X, g.Y, g.W, g.H, 6);
        if (on) c.Shade("#ffffff24", "#ffffff06", g.X, g.Y, g.W, g.H * .6);
        double cx = g.X + g.W * .3, cy = g.Y + m.BoardTop * .55, foot = g.Y + m.BoardTop * 1.02;
        var size = m.PcSlot(0).Size;
        for (var col = 0; col < m.PcCols; col++)
        {
            var lit = on && m.Items.Any(i => i.Index % m.PcCols == col && i.Spot == Spot.InPc);
            var x = m.PcSlot(col).X - size * .56;
            c.Stroke(lit ? "#5fb8a0" : "#2b4744", lit ? 1.6 : 1.2, new Outline().M(x, m.PcSlot(col).Y + (m.PcRows - 1) * (g.H - m.BoardTop - 36) / m.PcRows - size * .5).L(x, foot).L(cx + (col - m.PcCols / 2.0) * Math.Min(7, 40.0 / m.PcCols), cy));
        }
        Fan(c, cx, cy, m.BoardTop * .46, led, on, m.Time);
        for (var i = 0; i < 4; i++)
        {
            c.Box("#3c464e", g.X + g.W * (.62 + i * .08), g.Y + m.BoardTop * .14, g.W * .045, m.BoardTop * .8, 2);
            c.Box(on ? led : "#59636b", g.X + g.W * (.62 + i * .08), g.Y + m.BoardTop * .14, g.W * .045, m.BoardTop * .13);
        }
        for (var i = 0; i < m.PcCols * m.PcRows; i++)
        {
            var s = m.PcSlot(i);
            if (i < m.Items.Count && m.Items[i].Spot == Spot.InPc) continue;
            c.Box("#0a1514", s.X - s.Size * .48, s.Y - s.Size * 1.02, s.Size * .92, s.Size * .94, 2);
            c.BoxEdge("#365652", 1, s.X - s.Size * .48, s.Y - s.Size * 1.02, s.Size * .92, s.Size * .94, 2);
        }
        if (!on) c.Opacity(.25);
        foreach (var i in m.Items.Where(i => i.Spot == Spot.InPc)) Module(c, i, i.X, i.Y, i.Size);
        if (!on) c.Pop();
        c.Fill("#ffffff10", new Outline().M(g.X + g.W * .6, g.Y).L(g.X + g.W * .82, g.Y).L(g.X + g.W * .38, g.Bottom).L(g.X + g.W * .16, g.Bottom).Z());
        if (m.Stage == Stage.Scanning)
        {
            var y = g.Y + g.H * (m.Time * .45 % 1);
            c.Box("#cfeaf5", g.X, y, g.W, 2.5);
            c.Box("#cfeaf526", g.X, y - 34, g.W, 34);
        }
        c.Pop();
        c.Box("#0b0f12", g.X + 6, g.Bottom - 26, g.W - 12, 20, 4);
        c.Oval(!on ? "#cfeaf5" : m.PcLabelBad ? "#ff7a66" : Green, g.X + 18, g.Bottom - 16, 4, 4);
        c.Text(on ? m.PcLabel : "Restarting", Face.Heading, Math.Min(13, g.W / 10), !on ? "#cfeaf5" : m.PcLabelBad ? "#ff7a66" : Green, g.X + 29, g.Bottom - 16, Side.Left, g.W - 38);

        // front fans and power button
        var fx = p.Right - 26 * m.U;
        var fr = Math.Min(19 * m.U, p.H * .1);
        for (var i = 0; i < 3; i++) Fan(c, fx, p.Y + p.H * (.32 + i * .23), fr, led, on, m.Time);
        c.Ring(on ? led : "#59636b", 2.4, fx, p.Y + p.H * .12, 6 * m.U);
        c.Box("#2b3137", fx - 2.6, p.Y + p.H * .12 - 9 * m.U, 5.2, 7 * m.U);
        c.Box(on ? led : "#59636b", fx - 1.2, p.Y + p.H * .12 - 9 * m.U, 2.4, 8 * m.U, 1);
    }

    /// <summary>Draws the PC or the drive, squashed for a moment if it has just been slapped.</summary>
    private static void Dented(ICanvas c, SceneModel m, bool pc, Action draw)
    {
        if (m.SendOff is not { There: true } s || s.Pc != pc) { draw(); return; }
        var foot = m.Lid(s).Box.Bottom + 5;
        c.Move(0, foot);
        c.Scale(1, 1 - .045 * s.Dent);
        c.Move(0, -foot);
        draw();
        c.Pop(3);
    }

    /// <summary>The site manager on very long legs, clipboard over the lid.</summary>
    private static void Slap(ICanvas c, SceneModel m, Bit b, SendOff s)
    {
        var (lid, edge, side) = m.Lid(s);
        // The whole worker grows, the legs most of all. The boots stand beside the PC or the drive; the body ends up level with
        // its top edge, or a little lower in a flat window so the hard hat stays in the picture.
        double up = Math.Clamp(s.Reach, 0, 1.1), k = SceneModel.BitScale * (1 + .75 * up);
        var hips = Math.Max(lid.Y + 4, 44);
        var longer = ((b.Y - hips) / k - 14) * s.Reach;
        var lean = 2 * up + 3 * s.Down - 3 * s.Raise;
        Crews.Draw(c, Crew.You, b.X, b.Y, k, new Pose(m.Time, b.N, Facing: side, Hello: s.T > SendOff.Hit && s.T < SendOff.Lifted, Night: m.Night, Longer: longer, Lean: lean, Tool: false));

        // The clipboard floats beside the body: upright, raised, or flat on the lid. Its near end is the hinge.
        double sideX = b.X + side * (lean + 15) * k, sideY = b.Y - (longer + 15) * k;
        double x = sideX + (edge + side * 16 - sideX) * s.Down, y = sideY - 12 * s.Raise + (lid.Y - 1 - sideY + 12 * s.Raise) * s.Down;
        c.Move(x, y);
        c.Scale(side, 1);
        c.Turn(-90 - 15 * s.Raise + 90 * s.Down);
        c.Scale(k, k);
        c.Box("#7a4a22", -1, -8, 17, 8, 1.2);
        c.Box("#f3f5f2", .4, -7, 13, 6, .5);
        foreach (var line in new[] { 3.0, 6, 9 }) c.Box("#aeb7be", line, -6, .9, 4);
        c.Box("#ff6a13", 13, -5.6, 2.6, 3.2, .7);
        c.Pop(4);
    }

    private static void DriveBox(ICanvas c, SceneModel m)
    {
        var d = m.Drive;
        c.Oval("#00000044", d.X + d.W / 2, d.Bottom + 5, d.W * .55, 9);
        foreach (var k in new[] { .08, .8 }) c.Box(Dark, d.X + d.W * k, d.Bottom - 3, d.W * .12, 8, 2);
        c.Box("#8d959b", d.X + 4, d.Y + 3, d.W, d.H, 12);
        c.Shade("#dfe3e5", "#b4bbc0", d.X, d.Y, d.W, d.H, 12);
        c.Box("#1a1f23", d.X + 9, d.Y + 8, d.W - 18, d.H - 44 * m.U, 6);
        for (var i = 0; i < m.DriveCols * m.DriveRows; i++)
        {
            var s = m.DriveSlot(i);
            c.Box("#0c1013", s.X - s.Size * .5, s.Y - s.Size, s.Size, s.Size, 3);
        }
        foreach (var i in m.Items.Where(i => i.Spot == Spot.OnDrive)) Module(c, i, i.X, i.Y, i.Size);
        var ly = d.Bottom - 17 * m.U;
        c.Text(m.DriveLabel, Face.HeadingBold, 17 * m.U, Dark, d.X + 14, ly, Side.Left, d.W - 48);
        var active = m.Busy && m.Stage is (Stage.Packing or Stage.Restoring) && Math.Sin(m.Time * 22) > 0;
        c.Oval(active ? Orange : "#2a9d5c", d.Right - 20, ly, 4.5 * m.U, 4.5 * m.U);
    }

    private static void Monitor(ICanvas c, SceneModel m)
    {
        var s = m.Screen;
        double cx = s.X + s.W / 2, gy = m.DeskY;
        c.Box("#1d2126", cx - 13, s.Bottom, 26, gy + 8 - s.Bottom);
        c.Box("#1d2126", cx - 52, gy + 3, 104, 8, 3);
        c.Box("#15191c", s.X - 7, s.Y - 7, s.W + 14, s.H + 14, 9);
        c.Box("#12171b", s.X, s.Y, s.W, s.H, 4);
        c.Clip(s.X, s.Y, s.W, s.H, 4);
        var number = m.Progress is { } v ? $"{Math.Floor(v * 100 + 1e-6):0}%" : null;
        var nw = number is null ? 0 : c.Measure(number, Face.HeadingBold, 28) + 12;
        c.Text(m.Title, Face.HeadingBold, 20, "#ffffff", s.X + 16, s.Y + 28, Side.Left, s.W - 32 - nw);
        if (number is not null) c.Text(number, Face.HeadingBold, 28, m.Trouble ? "#ff7a66" : Amber, s.Right - 16, s.Y + 28, Side.Right);
        double by = s.Y + 50, bw = s.W - 32;
        c.Box("#ffffff26", s.X + 16, by, bw, 6);
        if (m.Progress is { } p) c.Box(m.Trouble ? Red : Orange, s.X + 16, by, bw * Math.Clamp(p, 0, 1), 6);
        else if (m.Busy)
        {
            c.Clip(s.X + 16, by, bw, 6);
            c.Box(Orange, s.X + 16 + (bw + 90) * (m.Time * .5 % 1) - 90, by, 90, 6);
            c.Pop();
        }
        var size = Readable(m, 13);
        var line = size * 1.46;
        var rows = Math.Max(0, (int)((s.H - 64) / line));
        var log = m.Log.Skip(Math.Max(0, m.Log.Count - rows)).ToList();
        for (var i = 0; i < log.Count; i++)
        {
            var y = s.Y + 66 + line * (i + .5);
            c.Text(log[i].Text, Face.Mono, size, i == log.Count - 1 ? "#ffffff" : "#a9b4bb", s.X + 16, y, Side.Left, bw - (log[i].Ok is null ? 0 : size * 4.4));
            if (log[i].Ok is { } ok) c.Text(ok ? "ok" : "failed", Face.Mono, size, ok ? Green : "#ff7a66", s.Right - 16, y, Side.Right);
        }
        c.Pop();
    }

    private static readonly double[] Levels = [.26, .54, .82];

    private static void Scaffold(ICanvas c, SceneModel m)
    {
        double x = m.Pc.Right + 3, w = 42 * Math.Max(m.U, .8), b = m.DeskY + 26, h = Math.Min(m.Pc.H * .8, 250);
        void Pole(double px, Ink col)
        {
            c.Box(col, px - 1.6, b - h, 3.2, h);
            c.Box("#4b545c", px - 4, b - 2, 8, 3);
        }
        Pole(x + 7, "#7d878e");
        Pole(x + w - 3, "#7d878e");
        var levels = h > 190 ? Levels : [.34, .74];
        foreach (var l in levels) c.Stroke("#8d979e", 1.8, new Outline().M(x + 3, b - h * l + h * .24).L(x + w, b - h * l));
        c.Box("#8d979e", x + 3, b - h * .99, w - 3, 1.8);
        for (var i = 0; i < levels.Length; i++)
        {
            var y = b - h * levels[i];
            c.Box("#8a6236", x - 1, y, w + 5, 2);
            c.Box("#c4935a", x - 1, y - 3, w + 5, 3.4);
            Crew[] who = i == 1 ? [Crew.Settings] : i == 0 ? [Crew.Drivers, Crew.Drivers] : [Crew.App, Crew.App];
            for (var k = 0; k < who.Length; k++)
                Crews.Draw(c, who[k], x + w * (who.Length == 1 ? .5 : .27 + k * .47), y - 3, 1.05 * Math.Max(m.U, .72),
                    new Pose(m.Time, i * 7 + k * 5 + 2, Facing: -1, Work: m.Busy, Asleep: m.Stage == Stage.Restarting, Night: m.Night));
        }
        Pole(x, "#b4bdc3");
        Pole(x + w, "#b4bdc3");
        foreach (var l in levels) c.Box(Orange, x, b - h * l - 12, w, 2);
    }

    /// <summary>Once it is finished they live there: on the roof and in the slots left free.</summary>
    private static void Lodgers(ICanvas c, SceneModel m)
    {
        for (var i = 0; i < 7; i++)
            if (m.Pc.Y > 26)
                Crews.Draw(c, (Crew)(i % 6), m.Pc.X + m.Pc.W * (.1 + i * .095), m.Pc.Y - 13 * (m.SendOff?.Toss ?? 0), 1.05 * Math.Max(m.U, .72), new Pose(m.Time, i * 3 + 1, Facing: i % 2 == 0 ? -1 : 1, Hello: i is 2 or 5, Night: m.Night));
        var size = m.PcSlot(0).Size;
        if (size < 26) return;
        var free = Enumerable.Range(0, m.PcCols * m.PcRows).Where(i => i >= m.Items.Count || m.Items[i].Spot != Spot.InPc).Take(4);
        foreach (var i in free)
        {
            var s = m.PcSlot(i);
            c.Box("#ffcf87", s.X - size * .44, s.Y - size * .98, size * .84, size * .86, 2);
            Crews.Draw(c, (Crew)(i % 6), s.X - size * .02, s.Y - size * .12, size / 46, new Pose(m.Time, i * 5 + 2, Facing: i % 2 == 0 ? 1 : -1, Night: false));
        }
    }
}
