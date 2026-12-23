using System.Globalization;

namespace Rekit.Scene;

/// <summary>A colour: 0xAARRGGBB.</summary>
public readonly record struct Ink(uint Argb)
{
    public byte A => (byte)(Argb >> 24);
    public byte R => (byte)(Argb >> 16);
    public byte G => (byte)(Argb >> 8);
    public byte B => (byte)Argb;

    /// <summary>#RRGGBB or #RRGGBBAA.</summary>
    public static Ink Hex(string s)
    {
        var v = uint.Parse(s.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return s.Length == 9 ? new Ink((v >> 8) | (v << 24)) : new Ink(0xFF000000 | v);
    }

    public static implicit operator Ink(string hex) => Hex(hex);

    /// <summary>Lighter for k above 0, darker below.</summary>
    public Ink Shade(double k)
    {
        uint F(byte v) => (uint)Math.Clamp(Math.Round(k > 0 ? v + (255 - v) * k : v * (1 + k)), 0, 255);
        return new Ink(((uint)A << 24) | (F(R) << 16) | (F(G) << 8) | F(B));
    }

    public Ink Fade(double alpha) => new(((uint)Math.Clamp(A * alpha, 0, 255) << 24) | (Argb & 0xFFFFFF));
}

public enum Verb : byte { Move, Line, Quad, Cubic, Close }

/// <summary>One outline, built once per use.</summary>
public sealed class Outline
{
    public readonly List<(Verb V, double A, double B, double C, double D, double E, double F)> Ops = new();
    public Outline M(double x, double y) { Ops.Add((Verb.Move, x, y, 0, 0, 0, 0)); return this; }
    public Outline L(double x, double y) { Ops.Add((Verb.Line, x, y, 0, 0, 0, 0)); return this; }
    public Outline Q(double cx, double cy, double x, double y) { Ops.Add((Verb.Quad, cx, cy, x, y, 0, 0)); return this; }
    public Outline C(double a, double b, double c, double d, double x, double y) { Ops.Add((Verb.Cubic, a, b, c, d, x, y)); return this; }
    public Outline Z() { Ops.Add((Verb.Close, 0, 0, 0, 0, 0, 0)); return this; }
}

public enum Face { Heading, HeadingBold, Label, Mono }
public enum Side { Left, Center, Right }

/// <summary>The few drawing commands the scene needs. WPF implements it in the app; tests implement it as SVG.</summary>
public interface ICanvas
{
    void Box(Ink fill, double x, double y, double w, double h, double r = 0);
    void BoxEdge(Ink edge, double width, double x, double y, double w, double h, double r = 0);
    void Oval(Ink fill, double cx, double cy, double rx, double ry);
    void Ring(Ink edge, double width, double cx, double cy, double r);
    void Fill(Ink fill, Outline shape);
    void Stroke(Ink edge, double width, Outline shape);
    /// <summary>A line icon on a 24 x 24 grid, SVG path syntax. The string is constant, so it can be cached.</summary>
    void Icon(string path, Ink edge, double width);
    /// <summary>Box filled top to bottom from one colour to the other.</summary>
    void Shade(Ink top, Ink bottom, double x, double y, double w, double h, double r = 0);
    /// <summary>Soft round glow, full colour in the middle and nothing at the rim.</summary>
    void Glow(Ink middle, double cx, double cy, double r);
    /// <summary>Text centred vertically on y.</summary>
    void Text(string s, Face face, double size, Ink fill, double x, double y, Side side = Side.Left, double maxWidth = 0);
    double Measure(string s, Face face, double size);
    void Move(double x, double y);
    void Scale(double x, double y);
    void Turn(double degrees);
    void Clip(double x, double y, double w, double h, double r = 0);
    void ClipTo(Outline shape);
    void Opacity(double a);
    /// <summary>Undo the last n Move, Scale, Turn, Clip or Opacity calls.</summary>
    void Pop(int n = 1);
}
