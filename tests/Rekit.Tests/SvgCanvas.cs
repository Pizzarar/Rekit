using System.Globalization;
using System.Text;
using Rekit.Scene;

namespace Rekit.Tests;

/// <summary>Draws the scene as SVG, so it can be checked and looked at without Windows.</summary>
internal sealed class SvgCanvas : ICanvas
{
    private readonly StringBuilder _s = new(), _defs = new();
    private int _id;
    public int Depth { get; private set; }
    public int Shapes { get; private set; }
    public List<string> Texts { get; } = new();

    private static string N(double v)
    {
        if (!double.IsFinite(v)) throw new InvalidOperationException("Not a number in a drawing command");
        return v.ToString("0.###", CultureInfo.InvariantCulture);
    }
    private static string Size(double v) => v >= 0 ? N(v) : throw new InvalidOperationException("Negative size in a drawing command");
    private static string C(Ink i) => $"rgb({i.R},{i.G},{i.B})\" {{0}}-opacity=\"{N(i.A / 255.0)}";
    private static string F(Ink i) => "fill=\"" + C(i).Replace("{0}", "fill") + "\"";
    private static string S(Ink i, double w) => "fill=\"none\" stroke-linecap=\"round\" stroke-linejoin=\"round\" stroke=\"" + C(i).Replace("{0}", "stroke") + $"\" stroke-width=\"{Size(w)}\"";
    private static string R(double x, double y, double w, double h, double r) => $"<rect x=\"{N(x)}\" y=\"{N(y)}\" width=\"{Size(w)}\" height=\"{Size(h)}\" rx=\"{N(r)}\"";
    private static string P(Outline o) => string.Join(" ", o.Ops.Select(p => p.V switch
    {
        Verb.Move => $"M{N(p.A)} {N(p.B)}",
        Verb.Line => $"L{N(p.A)} {N(p.B)}",
        Verb.Quad => $"Q{N(p.A)} {N(p.B)} {N(p.C)} {N(p.D)}",
        Verb.Cubic => $"C{N(p.A)} {N(p.B)} {N(p.C)} {N(p.D)} {N(p.E)} {N(p.F)}",
        _ => "Z",
    }));
    private void Add(string s) { _s.Append(s).Append('\n'); Shapes++; }
    private void Open(string s) { _s.Append(s); Depth++; }

    public void Box(Ink f, double x, double y, double w, double h, double r = 0) => Add(R(x, y, w, h, r) + " " + F(f) + "/>");
    public void BoxEdge(Ink e, double t, double x, double y, double w, double h, double r = 0) => Add(R(x, y, w, h, r) + " " + S(e, t) + "/>");
    public void Oval(Ink f, double cx, double cy, double rx, double ry) => Add($"<ellipse cx=\"{N(cx)}\" cy=\"{N(cy)}\" rx=\"{Size(rx)}\" ry=\"{Size(ry)}\" {F(f)}/>");
    public void Ring(Ink e, double t, double cx, double cy, double r) => Add($"<circle cx=\"{N(cx)}\" cy=\"{N(cy)}\" r=\"{Size(r)}\" {S(e, t)}/>");
    public void Fill(Ink f, Outline o) => Add($"<path d=\"{P(o)}\" {F(f)}/>");
    public void Stroke(Ink e, double t, Outline o) => Add($"<path d=\"{P(o)}\" {S(e, t)}/>");
    public void Icon(string path, Ink e, double t) => Add($"<path d=\"{path}\" {S(e, t)}/>");
    public void Shade(Ink a, Ink b, double x, double y, double w, double h, double r = 0)
    {
        var id = "g" + _id++;
        _defs.Append($"<linearGradient id=\"{id}\" x2=\"0\" y2=\"1\"><stop stop-color=\"{C(a).Replace("{0}", "stop")}\"/><stop offset=\"1\" stop-color=\"{C(b).Replace("{0}", "stop")}\"/></linearGradient>");
        Add(R(x, y, w, h, r) + $" fill=\"url(#{id})\"/>");
    }
    public void Glow(Ink m, double cx, double cy, double r)
    {
        var id = "g" + _id++;
        _defs.Append($"<radialGradient id=\"{id}\"><stop stop-color=\"{C(m).Replace("{0}", "stop")}\"/><stop offset=\"1\" stop-color=\"{C(m.Fade(0)).Replace("{0}", "stop")}\"/></radialGradient>");
        Add($"<circle cx=\"{N(cx)}\" cy=\"{N(cy)}\" r=\"{Size(r)}\" fill=\"url(#{id})\"/>");
    }
    public void Text(string s, Face f, double size, Ink fill, double x, double y, Side side = Side.Left, double maxWidth = 0)
    {
        Texts.Add(s);
        if (maxWidth > 0) while (s.Length > 1 && Measure(s, f, size) > maxWidth) s = s[..^2] + "…";
        var fam = f switch { Face.Mono => "DejaVu Sans Mono", Face.Label => "DejaVu Sans", _ => "Chakra Petch" };
        Add($"<text x=\"{N(x)}\" y=\"{N(y + size * .35)}\" font-family=\"{fam}\" font-size=\"{N(size * (f == Face.Label ? .86 : f == Face.Mono ? .92 : 1))}\" font-weight=\"{(f == Face.Mono ? 400 : 700)}\" text-anchor=\"{(side == Side.Left ? "start" : side == Side.Center ? "middle" : "end")}\" {F(fill)}>{System.Security.SecurityElement.Escape(s)}</text>");
    }
    public double Measure(string s, Face f, double size) => s.Length * size * .56;
    public void Move(double x, double y) => Open($"<g transform=\"translate({N(x)} {N(y)})\">");
    public void Scale(double x, double y) => Open($"<g transform=\"scale({N(x)} {N(y)})\">");
    public void Turn(double d) => Open($"<g transform=\"rotate({N(d)})\">");
    public void Clip(double x, double y, double w, double h, double r = 0)
    {
        var id = "c" + _id++;
        Open($"<clipPath id=\"{id}\">{R(x, y, w, h, r)}/></clipPath><g clip-path=\"url(#{id})\">");
    }
    public void ClipTo(Outline o)
    {
        var id = "c" + _id++;
        Open($"<clipPath id=\"{id}\"><path d=\"{P(o)}\"/></clipPath><g clip-path=\"url(#{id})\">");
    }
    public void Opacity(double a) => Open($"<g opacity=\"{N(a)}\">");
    public void Pop(int n = 1)
    {
        for (var i = 0; i < n; i++)
        {
            if (--Depth < 0) throw new InvalidOperationException("Pop without a matching push");
            _s.Append("</g>\n");
        }
    }

    public string Save(int w, int h) => $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{w}\" height=\"{h}\"><defs>{_defs}</defs>{_s}</svg>";
}
