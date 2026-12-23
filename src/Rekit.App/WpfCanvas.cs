using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Rekit.Scene;
using Rect = System.Windows.Rect;

namespace Rekit.App;

/// <summary>Draws the scene with WPF. Brushes, pens, icons and texts are kept between frames.</summary>
internal sealed class WpfCanvas : ICanvas
{
    public static readonly FontFamily Heading = new(new Uri("pack://application:,,,/Rekit;component/"), "./Fonts/#Chakra Petch, Segoe UI");
    private static readonly Typeface[] Faces =
    [
        new(Heading, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
        new(Heading, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
        new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
        new(new FontFamily("Cascadia Mono, Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
    ];
    private static readonly Dictionary<uint, SolidColorBrush> Brushes = new();
    private static readonly Dictionary<(uint, double), Pen> Pens = new();
    private static readonly Dictionary<string, Geometry> Paths = new();
    private readonly Dictionary<(string, Face, double, uint, double), FormattedText> _texts = new();

    public DrawingContext Dc { get; set; } = null!;
    public double PixelsPerDip { get; set; } = 1;

    private static Color Col(Ink i) => Color.FromArgb(i.A, i.R, i.G, i.B);

    private static SolidColorBrush Brush(Ink i)
    {
        if (Brushes.TryGetValue(i.Argb, out var b)) return b;
        if (Brushes.Count > 2000) Brushes.Clear(); // the finished PC's lights run through every colour
        b = new SolidColorBrush(Col(i));
        b.Freeze();
        return Brushes[i.Argb] = b;
    }

    private static Pen PenOf(Ink i, double w)
    {
        if (Pens.TryGetValue((i.Argb, w), out var p)) return p;
        if (Pens.Count > 2000) Pens.Clear();
        p = new Pen(Brush(i), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        p.Freeze();
        return Pens[(i.Argb, w)] = p;
    }

    private static Rect R(double x, double y, double w, double h) => new(x, y, Math.Max(0, w), Math.Max(0, h));

    private static StreamGeometry Geo(Outline o, bool filled)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
            foreach (var p in o.Ops)
                switch (p.V)
                {
                    case Verb.Move: c.BeginFigure(new Point(p.A, p.B), filled, filled); break;
                    case Verb.Line: c.LineTo(new Point(p.A, p.B), true, true); break;
                    case Verb.Quad: c.QuadraticBezierTo(new Point(p.A, p.B), new Point(p.C, p.D), true, true); break;
                    case Verb.Cubic: c.BezierTo(new Point(p.A, p.B), new Point(p.C, p.D), new Point(p.E, p.F), true, true); break;
                }
        g.Freeze();
        return g;
    }

    public void Box(Ink f, double x, double y, double w, double h, double r = 0)
    {
        if (r > 0) Dc.DrawRoundedRectangle(Brush(f), null, R(x, y, w, h), r, r);
        else Dc.DrawRectangle(Brush(f), null, R(x, y, w, h));
    }
    public void BoxEdge(Ink e, double t, double x, double y, double w, double h, double r = 0) => Dc.DrawRoundedRectangle(null, PenOf(e, t), R(x, y, w, h), r, r);
    public void Oval(Ink f, double cx, double cy, double rx, double ry) => Dc.DrawEllipse(Brush(f), null, new Point(cx, cy), rx, ry);
    public void Ring(Ink e, double t, double cx, double cy, double r) => Dc.DrawEllipse(null, PenOf(e, t), new Point(cx, cy), r, r);
    public void Fill(Ink f, Outline o) => Dc.DrawGeometry(Brush(f), null, Geo(o, true));
    public void Stroke(Ink e, double t, Outline o) => Dc.DrawGeometry(null, PenOf(e, t), Geo(o, false));

    public void Icon(string path, Ink e, double t)
    {
        if (!Paths.TryGetValue(path, out var g))
        {
            g = Geometry.Parse(path);
            g.Freeze();
            Paths[path] = g;
        }
        Dc.DrawGeometry(null, PenOf(e, t), g);
    }

    public void Shade(Ink a, Ink b, double x, double y, double w, double h, double r = 0)
    {
        var g = new LinearGradientBrush(Col(a), Col(b), 90);
        g.Freeze();
        Dc.DrawRoundedRectangle(g, null, R(x, y, w, h), r, r);
    }

    public void Glow(Ink m, double cx, double cy, double r)
    {
        var g = new RadialGradientBrush(Col(m), Col(m.Fade(0)));
        g.Freeze();
        Dc.DrawEllipse(g, null, new Point(cx, cy), r, r);
    }

    private FormattedText Layout(string s, Face f, double size, Ink fill, double max)
    {
        var key = (s, f, size, fill.Argb, max);
        if (_texts.TryGetValue(key, out var t)) return t;
        if (_texts.Count > 300) _texts.Clear();
        t = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Faces[(int)f], size * (f is Face.Label or Face.Mono ? .92 : 1), Brush(fill), PixelsPerDip);
        if (max > 0) (t.MaxTextWidth, t.MaxLineCount, t.Trimming) = (max, 1, TextTrimming.CharacterEllipsis);
        return _texts[key] = t;
    }

    public void Text(string s, Face f, double size, Ink fill, double x, double y, Side side = Side.Left, double maxWidth = 0)
    {
        if (s.Length == 0) return;
        var t = Layout(s, f, size, fill, Math.Max(0, maxWidth));
        Dc.DrawText(t, new Point(side == Side.Left ? x : side == Side.Center ? x - t.Width / 2 : x - t.Width, y - t.Height / 2));
    }

    public double Measure(string s, Face f, double size) => Layout(s, f, size, "#ffffff", 0).Width;
    public void Move(double x, double y) => Dc.PushTransform(new TranslateTransform(x, y));
    public void Scale(double x, double y) => Dc.PushTransform(new ScaleTransform(x, y));
    public void Turn(double d) => Dc.PushTransform(new RotateTransform(d));
    public void Clip(double x, double y, double w, double h, double r = 0) => Dc.PushClip(new RectangleGeometry(R(x, y, w, h), r, r));
    public void ClipTo(Outline o) => Dc.PushClip(Geo(o, true));
    public void Opacity(double a) => Dc.PushOpacity(a);
    public void Pop(int n = 1) { while (n-- > 0) Dc.Pop(); }
}
