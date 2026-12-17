using System.Globalization;
using System.Text;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Drawing;

/// <summary>How a line of the drawing is drawn. The page gives each its weight and dashes.</summary>
public enum LineStyle
{
    /// <summary>Visible outlines and edges.</summary>
    Visible,
    Hidden,
    Centre,

    /// <summary>Thread minor / major diameters and other thin continuous lines.</summary>
    Thin,
    Dimension,

    /// <summary>Filled arrowheads.</summary>
    Arrow,

    /// <summary>A cut face: closed loops filled with hatching (even-odd, so holes stay open).</summary>
    Section,

    /// <summary>Sheet border and title block.</summary>
    Frame,
}

/// <param name="Data">SVG path data in sheet millimetres, y down.</param>
public sealed record DrawingPath(LineStyle Style, string Data);

/// <param name="Anchor">"start", "middle" or "end".</param>
/// <param name="Rotate">Degrees, clockwise, about (X, Y).</param>
public sealed record DrawingText(double X, double Y, string Text, double Size, string Anchor = "middle", double Rotate = 0,
    bool Bold = false);

/// <summary>A place on the sheet, in millimetres from the top left.</summary>
public sealed record SheetBox(double X, double Y, double Width, double Height);

/// <summary>A finished 2D sheet, A3 landscape, ready to show or print.</summary>
/// <param name="LogoBox">Where the CAD system's logo goes; the picture comes from its adapter, not from here.</param>
public sealed record DrawingSheet(double Width, double Height, string Scale, IReadOnlyList<DrawingPath> Paths,
    IReadOnlyList<DrawingText> Texts, SheetBox LogoBox);

/// <summary>Collects lines and text in sheet millimetres (y down).</summary>
internal sealed class SheetBuilder
{
    public const double Width = 420;
    public const double Height = 297;

    public List<DrawingPath> Paths { get; } = [];

    public List<DrawingText> Texts { get; } = [];

    /// <summary>How far everything drawn so far reaches, sheet mm.</summary>
    public (double MinX, double MinY, double MaxX, double MaxY) Extent { get; private set; } =
        (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);

    public void Include(double x, double y) =>
        Extent = (Math.Min(Extent.MinX, x), Math.Min(Extent.MinY, y), Math.Max(Extent.MaxX, x), Math.Max(Extent.MaxY, y));

    public void Path(LineStyle style, string data) => Paths.Add(new DrawingPath(style, data));

    public void Polyline(LineStyle style, IReadOnlyList<PlanePoint> points, bool closed = false)
    {
        foreach (var p in points)
        {
            Include(p.X, p.Y);
        }

        Path(style, Data(points, closed));
    }

    public void Line(LineStyle style, double x1, double y1, double x2, double y2) =>
        Polyline(style, [new(x1, y1), new(x2, y2)]);

    public void Rectangle(LineStyle style, double x, double y, double width, double height) =>
        Polyline(style, [new(x, y), new(x + width, y), new(x + width, y + height), new(x, y + height)], closed: true);

    public void Circle(LineStyle style, double x, double y, double r)
    {
        Include(x - r, y - r);
        Include(x + r, y + r);
        Path(style, $"M{N(x - r)} {N(y)}a{N(r)} {N(r)} 0 1 0 {N(2 * r)} 0a{N(r)} {N(r)} 0 1 0 {N(-2 * r)} 0z");
    }

    public void Text(double x, double y, string text, double size = 3, string anchor = "middle", double rotate = 0, bool bold = false)
    {
        var width = TextWidth(text, size);
        var left = anchor == "start" ? x : anchor == "end" ? x - width : x - (width / 2);
        Include(left, y - (0.75 * size));
        Include(left + width, y + (0.2 * size));
        Texts.Add(new DrawingText(Math.Round(x, 3), Math.Round(y, 3), text, size, anchor, rotate, bold));
    }

    /// <summary>Text shrunk, if need be, to fit a box this wide.</summary>
    public void Fit(double x, double y, string text, double size, double width, bool bold = false, string anchor = "start") =>
        Text(x, y, text, Math.Min(size, width / Math.Max(1, text.Length * (bold ? 0.68 : 0.62))), anchor, bold: bold);

    public static double TextWidth(string text, double size) => text.Length * size * 0.56;

    public static string Data(IReadOnlyList<PlanePoint> points, bool closed)
    {
        var data = new StringBuilder();
        for (var i = 0; i < points.Count; i++)
        {
            data.Append(i == 0 ? 'M' : 'L').Append(N(points[i].X)).Append(' ').Append(N(points[i].Y));
        }

        return closed ? data.Append('z').ToString() : data.ToString();
    }

    private static string N(double v) => Math.Round(v, 3).ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// One view on the sheet: drawn in the part's millimetres (u to the right, v up), placed and scaled onto the
/// sheet. Dimension offsets are sheet millimetres, so dimensions look the same at every scale.
/// </summary>
internal sealed class View(SheetBuilder sheet, double scale, double originX, double originY)
{
    private const double Arrow = 3;

    /// <summary>Lettering about 3.5 mm high on the printed A3.</summary>
    public const double TextSize = 5;

    private const double CapHeight = 0.72 * TextSize;

    /// <summary>How far a vertical dimension line must stand from the part for its value, written level across
    /// it, to clear the part.</summary>
    public static double Clearance(double offset, string text) => Math.Max(offset, (SheetBuilder.TextWidth(text, TextSize) / 2) + 2);

    public double Scale => scale;

    public PlanePoint At(double u, double v) => new(originX + (u * scale), originY - (v * scale));

    public void Line(LineStyle style, double u1, double v1, double u2, double v2) =>
        sheet.Polyline(style, [At(u1, v1), At(u2, v2)]);

    public void Poly(LineStyle style, bool closed, params (double U, double V)[] points) =>
        sheet.Polyline(style, [.. points.Select(p => At(p.U, p.V))], closed);

    /// <summary>The same polyline above and below the axis (v = 0).</summary>
    public void Mirrored(LineStyle style, params (double U, double V)[] points)
    {
        Poly(style, false, points);
        Poly(style, false, [.. points.Select(p => (p.U, -p.V))]);
    }

    public void Circle(LineStyle style, double u, double v, double r)
    {
        var c = At(u, v);
        sheet.Circle(style, c.X, c.Y, r * scale);
    }

    /// <summary>Part of a circle, from <paramref name="fromDeg"/> anticlockwise through <paramref name="sweepDeg"/>.</summary>
    public void Arc(LineStyle style, double u, double v, double r, double fromDeg, double sweepDeg)
    {
        const int steps = 48;
        sheet.Polyline(style, [.. Enumerable.Range(0, steps + 1).Select(i =>
        {
            var a = (fromDeg + (sweepDeg * i / steps)) * Math.PI / 180;
            return At(u + (r * Math.Cos(a)), v + (r * Math.Sin(a)));
        })]);
    }

    /// <summary>Hatched cut face; further loops are holes in it.</summary>
    public void Section(params IReadOnlyList<(double U, double V)>[] loops) =>
        sheet.Path(LineStyle.Section, string.Concat(loops.Select(loop => SheetBuilder.Data([.. loop.Select(p => At(p.U, p.V))], closed: true))));

    /// <summary>A chain line, run 3 mm past what it centres.</summary>
    public void CentreLine(double u1, double v1, double u2, double v2)
    {
        var (a, b) = (At(u1, v1), At(u2, v2));
        var length = Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
        var (dx, dy) = length > 0 ? ((b.X - a.X) / length * 3, (b.Y - a.Y) / length * 3) : (0, 0);
        sheet.Line(LineStyle.Centre, a.X - dx, a.Y - dy, b.X + dx, b.Y + dy);
    }

    public void CentreMarks(double r)
    {
        CentreLine(-r, 0, r, 0);
        CentreLine(0, -r, 0, r);
    }

    /// <summary>Horizontal dimension from u1 to u2. The extension lines start at (u1, v1) and (u2, v2); the
    /// dimension line sits <paramref name="offset"/> sheet mm below the lower (or, negative, above the upper).</summary>
    public void Horizontal(double u1, double v1, double u2, double v2, double offset, string text)
    {
        var (a, b) = (At(u1, v1), At(u2, v2));
        if (a.X > b.X)
        {
            (a, b) = (b, a);
        }

        var y = offset >= 0 ? Math.Max(a.Y, b.Y) + offset : Math.Min(a.Y, b.Y) + offset;
        var past = offset >= 0 ? 1.5 : -1.5;
        sheet.Line(LineStyle.Dimension, a.X, a.Y + (past / 2), a.X, y + past);
        sheet.Line(LineStyle.Dimension, b.X, b.Y + (past / 2), b.X, y + past);

        var width = SheetBuilder.TextWidth(text, TextSize);
        var fits = b.X - a.X >= width + (2 * Arrow) + 1;
        if (fits)
        {
            sheet.Line(LineStyle.Dimension, a.X, y, b.X, y);
            Head(a.X, y, 1, 0);
            Head(b.X, y, -1, 0);
            sheet.Text((a.X + b.X) / 2, y - 1, text, TextSize);
        }
        else
        {
            // Arrows outside, value to the right
            sheet.Line(LineStyle.Dimension, a.X - (2 * Arrow), y, b.X + (2 * Arrow) + width, y);
            Head(a.X, y, -1, 0);
            Head(b.X, y, 1, 0);
            sheet.Text(b.X + (2 * Arrow), y - 1, text, TextSize, "start");
        }
    }

    /// <summary>Vertical dimension from v1 to v2, <paramref name="offset"/> sheet mm to the right of the
    /// rightmost extension point (negative: to the left of the leftmost), or further if the value needs it.
    /// The value is written level, in a break in the dimension line.</summary>
    public void Vertical(double v1, double u1, double v2, double u2, double offset, string text)
    {
        var (a, b) = (At(u1, v1), At(u2, v2));
        if (a.Y > b.Y)
        {
            (a, b) = (b, a);
        }

        var x = offset >= 0 ? Math.Max(a.X, b.X) + Clearance(offset, text) : Math.Min(a.X, b.X) - Clearance(-offset, text);
        var past = offset >= 0 ? 1.5 : -1.5;
        sheet.Line(LineStyle.Dimension, a.X + (past / 2), a.Y, x + past, a.Y);
        sheet.Line(LineStyle.Dimension, b.X + (past / 2), b.Y, x + past, b.Y);

        const double gap = CapHeight + 2;
        if (b.Y - a.Y >= gap + (2 * Arrow) + 1)
        {
            var middle = (a.Y + b.Y) / 2;
            sheet.Line(LineStyle.Dimension, x, a.Y, x, middle - (gap / 2));
            sheet.Line(LineStyle.Dimension, x, middle + (gap / 2), x, b.Y);
            Head(x, a.Y, 0, 1);
            Head(x, b.Y, 0, -1);
            sheet.Text(x, middle + (CapHeight / 2), text, TextSize);
        }
        else
        {
            // Arrows outside, value above
            sheet.Line(LineStyle.Dimension, x, a.Y - (2 * Arrow), x, b.Y + (2 * Arrow));
            Head(x, a.Y, 0, -1);
            Head(x, b.Y, 0, 1);
            sheet.Text(x, a.Y - (2 * Arrow) - 1, text, TextSize);
        }
    }

    /// <summary>A note with an arrow to (u, v); the text end is offset in sheet mm (dy positive downwards).</summary>
    public void Leader(double u, double v, double dx, double dy, string text)
    {
        var tip = At(u, v);
        var (x, y) = (tip.X + dx, tip.Y + dy);
        var right = dx >= 0;
        var end = x + ((right ? 1 : -1) * (SheetBuilder.TextWidth(text, TextSize) + 1));
        sheet.Polyline(LineStyle.Dimension, [tip, new(x, y), new(end, y)]);
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        if (length > 0)
        {
            Head(tip.X, tip.Y, dx / length, dy / length);
        }

        sheet.Text((x + end) / 2, y - 1, text, TextSize);
    }

    /// <summary>Arrowhead with its tip at (x, y), its body going towards (dx, dy).</summary>
    private void Head(double x, double y, double dx, double dy)
    {
        const double half = 0.45;
        sheet.Polyline(LineStyle.Arrow,
        [
            new(x, y),
            new(x + (dx * Arrow) - (dy * half), y + (dy * Arrow) + (dx * half)),
            new(x + (dx * Arrow) + (dy * half), y + (dy * Arrow) - (dx * half)),
        ], closed: true);
    }
}
