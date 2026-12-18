using System.Globalization;
using System.Text;

namespace FastenerStudio.Core.Drawing;

/// <summary>
/// Writes a <see cref="DrawingSheet"/> as an ASCII DXF (release 12, which every CAD system and viewer reads):
/// millimetres, y up, one layer per line style, true lines, arcs and circles, filled arrowheads and text.
/// Hatching is left out (the cut face's outline is there). Nothing else is added or measured.
/// </summary>
public static class DxfWriter
{
    private const double TextCapHeight = 0.72;

    private static readonly (LineStyle Style, string Layer, int Colour, string LineType)[] Layers =
    [
        (LineStyle.Visible, "VISIBLE", 7, "CONTINUOUS"),
        (LineStyle.Hidden, "HIDDEN", 8, "DASHED"),
        (LineStyle.Centre, "CENTRE", 1, "CENTER"),
        (LineStyle.Thin, "THIN", 7, "CONTINUOUS"),
        (LineStyle.Dimension, "DIMENSION", 3, "CONTINUOUS"),
        (LineStyle.Arrow, "ARROW", 3, "CONTINUOUS"),
        (LineStyle.Section, "SECTION", 4, "CONTINUOUS"),
        (LineStyle.Frame, "FRAME", 7, "CONTINUOUS"),
    ];

    private const string TextLayer = "TEXT";

    public static string Write(DrawingSheet sheet)
    {
        var w = new Writer();
        w.Pair(0, "SECTION");
        w.Pair(2, "HEADER");
        w.Pair(9, "$ACADVER");
        w.Pair(1, "AC1009");
        w.Pair(9, "$EXTMIN");
        w.Point(0, 0);
        w.Pair(9, "$EXTMAX");
        w.Point(sheet.Width, sheet.Height);
        w.Pair(0, "ENDSEC");

        w.Pair(0, "SECTION");
        w.Pair(2, "TABLES");

        w.Pair(0, "TABLE");
        w.Pair(2, "LTYPE");
        w.Pair(70, 3);
        LineType(w, "CONTINUOUS", "Solid line", []);
        LineType(w, "DASHED", "Dashed", [4.0, -2.0]);
        LineType(w, "CENTER", "Centre", [12.0, -2.0, 2.0, -2.0]);
        w.Pair(0, "ENDTAB");

        w.Pair(0, "TABLE");
        w.Pair(2, "LAYER");
        w.Pair(70, Layers.Length + 1);
        foreach (var (_, layer, colour, lineType) in Layers)
        {
            Layer(w, layer, colour, lineType);
        }

        Layer(w, TextLayer, 7, "CONTINUOUS");
        w.Pair(0, "ENDTAB");

        w.Pair(0, "TABLE");
        w.Pair(2, "STYLE");
        w.Pair(70, 1);
        w.Pair(0, "STYLE");
        w.Pair(2, "STANDARD");
        w.Pair(70, 0);
        w.Pair(40, 0.0);
        w.Pair(41, 1.0);
        w.Pair(50, 0.0);
        w.Pair(71, 0);
        w.Pair(42, 2.5);
        w.Pair(3, "txt");
        w.Pair(4, string.Empty);
        w.Pair(0, "ENDTAB");
        w.Pair(0, "ENDSEC");

        w.Pair(0, "SECTION");
        w.Pair(2, "ENTITIES");
        foreach (var path in sheet.Paths)
        {
            var layer = Layers.First(l => l.Style == path.Style).Layer;
            Path(w, layer, path.Style, path.Data, sheet.Height);
        }

        foreach (var t in sheet.Texts)
        {
            Text(w, t, sheet.Height);
        }

        w.Pair(0, "ENDSEC");
        w.Pair(0, "EOF");
        return w.ToString();
    }

    /// <summary>Text as DXF carries it: ASCII, with the diameter, degree and plus-minus codes.</summary>
    public static string Encode(string text)
    {
        var s = new StringBuilder();
        foreach (var c in text)
        {
            switch (c)
            {
                case '⌀' or 'Ø' or 'ø' or '∅':
                    s.Append("%%c");
                    break;
                case '°':
                    s.Append("%%d");
                    break;
                case '±':
                    s.Append("%%p");
                    break;
                case '×':
                    s.Append('x');
                    break;
                case '−' or '–' or '—':
                    s.Append('-');
                    break;
                case 'µ' or 'μ':
                    s.Append('u');
                    break;
                case '≤':
                    s.Append("<=");
                    break;
                case '≥':
                    s.Append(">=");
                    break;
                case '%':
                    s.Append("%%%");
                    break;
                case < ' ':
                    s.Append(' ');
                    break;
                case <= '~':
                    s.Append(c);
                    break;
                default:
                    var plain = c.ToString().Normalize(NormalizationForm.FormD).Where(ch => ch <= '~' && ch >= ' ').ToArray();
                    s.Append(plain.Length > 0 ? new string(plain) : "?");
                    break;
            }
        }

        return s.ToString();
    }

    private static void LineType(Writer w, string name, string description, double[] pattern)
    {
        w.Pair(0, "LTYPE");
        w.Pair(2, name);
        w.Pair(70, 0);
        w.Pair(3, description);
        w.Pair(72, 65);
        w.Pair(73, pattern.Length);
        w.Pair(40, pattern.Sum(Math.Abs));
        foreach (var p in pattern)
        {
            w.Pair(49, p);
        }
    }

    private static void Layer(Writer w, string name, int colour, string lineType)
    {
        w.Pair(0, "LAYER");
        w.Pair(2, name);
        w.Pair(70, 0);
        w.Pair(62, colour);
        w.Pair(6, lineType);
    }

    /// <summary>CAD fonts (txt, romans) run wider than the page's Arial at the same height: this squeezes them to match.</summary>
    private const double CadFontWidthFactor = 0.8;

    // Arial's advance widths in 1/1000 em for ASCII 32..126
    private static readonly short[] ArialWidths =
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584,
    ];

    /// <summary>How wide the page draws a text (Arial, <paramref name="size"/> mm), to place it as the page does.</summary>
    public static double TextWidth(string text, double size, bool bold = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        double units = 0;
        foreach (var c in text)
        {
            units += c is >= ' ' and <= '~' ? ArialWidths[c - ' '] : c == '\u2300' ? 778 : 556;
        }

        return units / 1000 * size * (bold ? 1.06 : 1);
    }

    private static void Text(Writer w, DrawingText t, double height)
    {
        if (string.IsNullOrWhiteSpace(t.Text))
        {
            return;
        }

        // Always written left-aligned, from a start point worked out here: viewers differ in how they treat the
        // alignment point, and in the width of their font, so the text is placed where the page's own text is
        // (by its estimated width in the page's font) and squeezed to a typical CAD font's width.
        var width = TextWidth(t.Text, t.Size, t.Bold);
        var back = t.Anchor switch { "middle" => width / 2, "end" => width, _ => 0 };
        var turn = t.Rotate * Math.PI / 180;
        var rotation = Normalise(-t.Rotate);
        w.Pair(0, "TEXT");
        w.Pair(8, TextLayer);
        w.Point(t.X - (back * Math.Cos(turn)), height - (t.Y - (back * Math.Sin(turn))));
        w.Pair(40, t.Size * TextCapHeight);
        w.Pair(1, Encode(t.Text));
        if (rotation != 0)
        {
            w.Pair(50, rotation);
        }

        w.Pair(41, CadFontWidthFactor);
        w.Pair(7, "STANDARD");
    }

    private static void Path(Writer w, string layer, LineStyle style, string data, double height)
    {
        var tokens = Tokens(data);
        var i = 0;
        double x = 0, y = 0, startX = 0, startY = 0;
        var command = ' ';
        var run = new List<(double X, double Y)>();
        (double Cx, double Cy, double R, double Start, double Delta)? lastArc = null;

        void Flush()
        {
            if (style == LineStyle.Arrow && run.Count >= 3)
            {
                w.Pair(0, "SOLID");
                w.Pair(8, layer);
                w.Point(run[0].X, height - run[0].Y, 0);
                w.Point(run[1].X, height - run[1].Y, 1);
                w.Point(run[2].X, height - run[2].Y, 3);
                w.Point(run[2].X, height - run[2].Y, 2);
            }
            else
            {
                for (var k = 1; k < run.Count; k++)
                {
                    Line(w, layer, run[k - 1].X, run[k - 1].Y, run[k].X, run[k].Y, height);
                }
            }

            run.Clear();
        }

        while (i < tokens.Count)
        {
            if (tokens[i].Letter is { } letter)
            {
                command = letter;
                i++;
                if (char.ToUpperInvariant(command) == 'Z')
                {
                    if (run.Count > 0 && (run[^1].X != startX || run[^1].Y != startY))
                    {
                        run.Add((startX, startY));
                    }

                    Flush();
                    x = startX;
                    y = startY;
                    lastArc = null;
                }

                continue;
            }

            var rel = char.IsLower(command);
            switch (char.ToUpperInvariant(command))
            {
                case 'M':
                    Flush();
                    x = Num(tokens, ref i) + (rel ? x : 0);
                    y = Num(tokens, ref i) + (rel ? y : 0);
                    startX = x;
                    startY = y;
                    run.Add((x, y));
                    command = rel ? 'l' : 'L';
                    lastArc = null;
                    break;
                case 'L':
                    x = Num(tokens, ref i) + (rel ? x : 0);
                    y = Num(tokens, ref i) + (rel ? y : 0);
                    run.Add((x, y));
                    lastArc = null;
                    break;
                case 'H':
                    x = Num(tokens, ref i) + (rel ? x : 0);
                    run.Add((x, y));
                    lastArc = null;
                    break;
                case 'V':
                    y = Num(tokens, ref i) + (rel ? y : 0);
                    run.Add((x, y));
                    lastArc = null;
                    break;
                case 'A':
                    var rx = Num(tokens, ref i);
                    var ry = Num(tokens, ref i);
                    _ = Num(tokens, ref i);
                    var large = Num(tokens, ref i) != 0;
                    var sweep = Num(tokens, ref i) != 0;
                    var ex = Num(tokens, ref i) + (rel ? x : 0);
                    var ey = Num(tokens, ref i) + (rel ? y : 0);
                    if (Math.Abs(rx - ry) > 1e-6)
                    {
                        throw new InvalidOperationException("Elliptical arcs are not part of the drawings.");
                    }

                    Flush();
                    var arc = ArcOf(x, y, ex, ey, rx, large, sweep);
                    if (lastArc is { } prev && Math.Abs(prev.Cx - arc.Cx) < 1e-6 && Math.Abs(prev.Cy - arc.Cy) < 1e-6 &&
                        Math.Abs(Math.Abs(prev.Delta) + Math.Abs(arc.Delta) - (2 * Math.PI)) < 1e-6)
                    {
                        // Two halves of one circle: a circle, not two arcs.
                        w.RemoveLastEntity();
                        w.Pair(0, "CIRCLE");
                        w.Pair(8, layer);
                        w.Point(arc.Cx, height - arc.Cy);
                        w.Pair(40, arc.R);
                        lastArc = null;
                    }
                    else
                    {
                        w.BeginEntity();
                        w.Pair(0, "ARC");
                        w.Pair(8, layer);
                        w.Point(arc.Cx, height - arc.Cy);
                        w.Pair(40, arc.R);

                        // The sheet is y down: mirroring it turns every angle round and every sweep the other way.
                        var s = -arc.Start;
                        var d = -arc.Delta;
                        var from = d >= 0 ? s : s + d;
                        var to = d >= 0 ? s + d : s;
                        w.Pair(50, Normalise(from * 180 / Math.PI));
                        w.Pair(51, Normalise(to * 180 / Math.PI));
                        lastArc = arc;
                    }

                    x = ex;
                    y = ey;
                    break;
                default:
                    throw new InvalidOperationException($"Path command '{command}' is not supported.");
            }
        }

        Flush();
    }

    /// <summary>The centre, radius and angles of an SVG endpoint arc (angles in the sheet's own y-down plane).</summary>
    private static (double Cx, double Cy, double R, double Start, double Delta) ArcOf(
        double x1, double y1, double x2, double y2, double r, bool large, bool sweep)
    {
        var mx = (x1 - x2) / 2;
        var my = (y1 - y2) / 2;
        var d2 = (mx * mx) + (my * my);
        var radius = Math.Max(r, Math.Sqrt(d2));
        var factor = Math.Sqrt(Math.Max(0, ((radius * radius) - d2) / d2));
        if (large == sweep)
        {
            factor = -factor;
        }

        var cx = ((x1 + x2) / 2) + (factor * my);
        var cy = ((y1 + y2) / 2) - (factor * mx);
        var start = Math.Atan2(y1 - cy, x1 - cx);
        var end = Math.Atan2(y2 - cy, x2 - cx);
        var delta = end - start;
        if (sweep && delta < 0)
        {
            delta += 2 * Math.PI;
        }
        else if (!sweep && delta > 0)
        {
            delta -= 2 * Math.PI;
        }

        return (cx, cy, radius, start, delta);
    }

    private static void Line(Writer w, string layer, double x1, double y1, double x2, double y2, double height)
    {
        w.BeginEntity();
        w.Pair(0, "LINE");
        w.Pair(8, layer);
        w.Point(x1, height - y1, 0);
        w.Point(x2, height - y2, 1);
    }

    private static double Normalise(double degrees)
    {
        var d = degrees % 360;
        return Math.Round(d < 0 ? d + 360 : d, 4);
    }

    private static double Num(List<Token> tokens, ref int i)
    {
        if (i >= tokens.Count || tokens[i].Letter is not null)
        {
            throw new InvalidOperationException("A path ends in the middle of a command.");
        }

        return tokens[i++].Value;
    }

    private readonly record struct Token(char? Letter, double Value);

    private static List<Token> Tokens(string data)
    {
        var list = new List<Token>();
        var i = 0;
        while (i < data.Length)
        {
            var c = data[i];
            if (char.IsLetter(c))
            {
                list.Add(new Token(c, 0));
                i++;
            }
            else if (c is ' ' or ',' or '\t' or '\r' or '\n')
            {
                i++;
            }
            else
            {
                var start = i;
                i++;
                var seenDot = c == '.';
                while (i < data.Length && (char.IsDigit(data[i]) || (data[i] == '.' && !seenDot)))
                {
                    seenDot |= data[i] == '.';
                    i++;
                }

                list.Add(new Token(null, double.Parse(data.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture)));
            }
        }

        return list;
    }

    /// <summary>The DXF text, group code and value on alternate lines. Remembers where the last entity began.</summary>
    private sealed class Writer
    {
        private readonly StringBuilder _text = new();
        private int _entityStart = -1;

        public void BeginEntity() => _entityStart = _text.Length;

        public void RemoveLastEntity()
        {
            if (_entityStart >= 0)
            {
                _text.Length = _entityStart;
                _entityStart = -1;
            }
        }

        public void Pair(int code, string value) => _text.Append(code.ToString(CultureInfo.InvariantCulture).PadLeft(3)).Append("\r\n").Append(value).Append("\r\n");

        public void Pair(int code, int value) => Pair(code, value.ToString(CultureInfo.InvariantCulture));

        public void Pair(int code, double value) => Pair(code, Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture));

        public void Point(double x, double y, int index = 0)
        {
            Pair(10 + index, x);
            Pair(20 + index, y);
            Pair(30 + index, 0.0);
        }

        public override string ToString() => _text.ToString();
    }
}
