using System.Globalization;
using FastenerStudio.Core.Misc;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Drawing;

/// <summary>Circlips, O-rings and shaft seals on the A3 sheet.</summary>
public static class MiscDrawingSheet
{
    private const double TableX = 326;

    public static DrawingSheet Build(MiscEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (!evaluation.IsValid || evaluation.Type is null)
        {
            throw new ArgumentException("The part has problems: " + string.Join(" ", evaluation.Problems), nameof(evaluation));
        }

        return evaluation.Type.Kind switch
        {
            MiscKind.ShaftCirclip or MiscKind.BoreCirclip => Circlip(evaluation),
            MiscKind.ORing => ORing(evaluation),
            _ => Seal(evaluation),
        };
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static TitleBlock Title(MiscEvaluation e, double volume) =>
        new(e.Description, e.FileStem, e.MaterialLabel.ToUpperInvariant(), TitleData.HeatTreatment(e), TitleData.NotApplicable,
            TitleData.Weight(e, volume));

    /// <summary>The ring from the front with its holes, and from the side; every value in a table, the groove
    /// included.</summary>
    private static DrawingSheet Circlip(MiscEvaluation e)
    {
        var shape = MiscRecipe.CirclipShape(e);
        var box = shape.Bounds();
        var midY = (box.MinY + box.MaxY) / 2;
        (double U, double V)[] Loop(SketchLoop loop) => [.. SketchGeometry.Outline(loop).Select(p => (p.X, p.Y - midY))];

        var front = new ViewPlan(view =>
        {
            foreach (var loop in shape.Loops)
            {
                view.Poly(LineStyle.Visible, true, Loop(loop));
            }

            view.CentreLine(box.MinX, -midY, box.MaxX, -midY);
            view.CentreLine(0, box.MinY - midY, 0, box.MaxY - midY);
        });

        var s = e["s"];
        var side = new ViewPlan(view =>
        {
            (double U, double V)[] edge = [(0, box.MinY - midY), (s, box.MinY - midY), (s, box.MaxY - midY), (0, box.MaxY - midY)];
            view.Poly(LineStyle.Visible, true, edge);
            view.CentreLine(-1, -midY, s + 1, -midY);
            view.Horizontal(0, box.MinY - midY, s, box.MinY - midY, 10, "s " + F(s));
        });

        var sheet = SheetLayout.Compose(Title(e, shape.Volume()), [front, side], areaWidth: TableX - 16);
        return WithTable(sheet, "RING", e.Dimensions, "GROOVE", e.Groove);
    }

    /// <summary>From the end, and a section through it.</summary>
    private static DrawingSheet ORing(MiscEvaluation e)
    {
        var (ri, d2) = (e["d1"] / 2, e["d2"]);
        var r = d2 / 2;
        var centre = ri + r;
        var end = new ViewPlan(view =>
        {
            view.Circle(LineStyle.Visible, 0, 0, ri);
            view.Circle(LineStyle.Visible, 0, 0, ri + d2);
            view.CentreMarks(ri + d2);
        });

        var section = new ViewPlan(view =>
        {
            foreach (var sign in new[] { 1.0, -1.0 })
            {
                (double U, double V)[] circle = [.. Enumerable.Range(0, 64).Select(i =>
                    (r * Math.Cos(2 * Math.PI * i / 64), (sign * centre) + (r * Math.Sin(2 * Math.PI * i / 64))))];
                view.Section(circle);
                view.Poly(LineStyle.Visible, true, circle);
            }

            view.CentreLine(-r, 0, r, 0);
            view.Vertical(-ri, 0, ri, 0, 8 + (r * view.Scale), "d1 " + F(e["d1"]));
            view.Horizontal(-r, centre, r, centre, -(4 + (r * view.Scale)), "d2 " + F(d2));
        });

        var volume = MiscRecipe.Build(e).Expected!.VolumeMm3!.Value;
        return SheetLayout.Compose(Title(e, volume), [end, section]);
    }

    /// <summary>From the end, and a section through the simplified lip seal.</summary>
    private static DrawingSheet Seal(MiscEvaluation e)
    {
        var profile = MiscRecipe.SealSection(e);
        var (ri, ro, b) = (e["d1"] / 2, e["D"] / 2, e["b"]);
        var section = new ViewPlan(view =>
        {
            // The back face (z = 0) on the left
            (double U, double V)[] upper = [.. profile.Points.Select(p => (p.Z - (b / 2), p.R))];
            (double U, double V)[] lower = [.. upper.Select(p => (p.U, -p.V))];
            view.Section(upper);
            view.Section(lower);
            view.Poly(LineStyle.Visible, true, upper);
            view.Poly(LineStyle.Visible, true, lower);
            view.Line(LineStyle.Visible, -b / 2, -ri, -b / 2, ri);
            view.CentreLine(-b / 2, 0, b / 2, 0);
            view.Horizontal(-b / 2, -ro, b / 2, -ro, 9, "b " + F(b));
            view.Vertical(-ri, -b / 2, ri, -b / 2, -8, "d1 " + F(e["d1"]));
            view.Vertical(-ro, b / 2, ro, b / 2, 9, "D " + F(e["D"]));
        });

        var wall = profile.Points[4].R;
        var lip = profile.Points[2].R;
        var end = new ViewPlan(view =>
        {
            view.Circle(LineStyle.Visible, 0, 0, ro);
            view.Circle(LineStyle.Hidden, 0, 0, wall);
            view.Circle(LineStyle.Hidden, 0, 0, lip);
            view.Circle(LineStyle.Visible, 0, 0, ri);
            view.CentreMarks(ro);
        });

        return SheetLayout.Compose(Title(e, profile.Volume()), [end, section]);
    }

    /// <summary>The dimensions as tables beside the views.</summary>
    private static DrawingSheet WithTable(DrawingSheet sheet, string heading, IReadOnlyList<Fasteners.DimensionValue> rows,
        string secondHeading, IReadOnlyList<Fasteners.DimensionValue> secondRows)
    {
        const double row = 6.5;
        const double width = 80;
        var table = new SheetBuilder();
        var y = 14.0;
        foreach (var (title, values) in new[] { (heading, rows), (secondHeading, secondRows) })
        {
            table.Rectangle(LineStyle.Frame, TableX, y, width, (values.Count + 1) * row);
            table.Text(TableX + 2, y + 4.6, title, 3.2, "start", bold: true);
            table.Text(TableX + width - 2, y + 4.6, "mm", 3.2, "end", bold: true);
            for (var i = 0; i < values.Count; i++)
            {
                var top = y + ((i + 1) * row);
                table.Line(LineStyle.Dimension, TableX, top, TableX + width, top);
                table.Fit(TableX + 2, top + 4.6, values[i].Label, 3.4, width - 20);
                table.Text(TableX + width - 2, top + 4.6, values[i].Value.ToString("0.###", CultureInfo.InvariantCulture), 3.4, "end");
            }

            y += ((values.Count + 1) * row) + 6;
        }

        return sheet with { Paths = [.. sheet.Paths, .. table.Paths], Texts = [.. sheet.Texts, .. table.Texts] };
    }
}
