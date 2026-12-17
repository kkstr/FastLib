using System.Globalization;
using FastenerStudio.Core.Gears;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Drawing;

/// <summary>
/// Gears on the A3 sheet, after the usual drafting convention (AS 1100 / ISO 2203): a section along the axis in
/// which the teeth are not hatched, the pitch surface as a chain line, the hand of a helix as three thin lines,
/// and the gear data in a table.
/// </summary>
public static class GearDrawingSheet
{
    public static DrawingSheet Build(GearEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (!evaluation.IsValid || evaluation.Type is null)
        {
            throw new ArgumentException("The gear has problems: " + string.Join(" ", evaluation.Problems), nameof(evaluation));
        }

        IReadOnlyList<ViewPlan> views = evaluation.Type.Kind switch
        {
            GearKind.Rack => Rack(evaluation),
            GearKind.Internal => Ring(evaluation),
            GearKind.Worm => Worm(evaluation),
            GearKind.Wheel => Wheel(evaluation),
            _ => External(evaluation),
        };

        var volume = GearRecipe.Build(evaluation).Expected!.VolumeMm3!.Value;
        var title = new TitleBlock(evaluation.Description, evaluation.FileStem, evaluation.MaterialLabel.ToUpperInvariant(),
            TitleData.NotApplicable, TitleData.NotApplicable, TitleData.Weight(evaluation, volume));
        var sheet = SheetLayout.Compose(title, views, areaWidth: SheetLayout.AreaBesideTables);

        List<(string Label, string Value)> rows = [.. evaluation.Data];
        if (evaluation.Type.Kind != GearKind.Rack)
        {
            rows.Add(("Tooth flanks are representative", ""));
        }

        return SheetLayout.WithTables(sheet, [new SheetTable("GEAR DATA", "mm", rows)]);
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>A closed outline as seen from the z = 0 end: from there +X is to the left.</summary>
    private static (double U, double V)[] End(IEnumerable<PlanePoint> points) => [.. points.Select(p => (-p.X, p.Y))];

    // ---------------------------------------------------------------- spur and helical

    private static ViewPlan[] External(GearEvaluation e)
    {
        var (s, form, width) = (e.Sizes, e.Sizes.Form!, e["width"]);
        var (bore, hub, hubLength) = (e["bore"] / 2, e["hubDiameter"] / 2, e["hubLength"]);
        var helical = e.Type!.Kind == GearKind.Helical;

        var end = new ViewPlan(view =>
        {
            view.Poly(LineStyle.Visible, true, End(form.Outline()));
            view.Circle(LineStyle.Centre, 0, 0, s.PitchRadius);
            if (bore > 0)
            {
                view.Circle(LineStyle.Visible, 0, 0, bore);
            }

            view.CentreMarks(s.TipRadius);
        });

        var side = new ViewPlan(view =>
        {
            var hasHub = hub > 0 && hubLength > 0;
            var total = width + (hasHub ? hubLength : 0);

            (double U, double V)[] outline = hasHub
                ? [(0, s.TipRadius), (width, s.TipRadius), (width, hub), (total, hub), (total, -hub), (width, -hub), (width, -s.TipRadius), (0, -s.TipRadius)]
                : [(0, s.TipRadius), (width, s.TipRadius), (width, -s.TipRadius), (0, -s.TipRadius)];

            // Cut from the bore out to the roots; the teeth are left unhatched
            (double U, double V)[] cut = hasHub
                ? [(0, bore), (0, s.RootRadius), (width, s.RootRadius), (width, hub), (total, hub), (total, bore)]
                : [(0, bore), (0, s.RootRadius), (width, s.RootRadius), (width, bore)];
            (double U, double V)[] below = [.. cut.Select(p => (p.U, -p.V))];

            // A helical gear is half in section: the lower half shows the teeth from outside, with their hand
            view.Section(cut);
            view.Poly(LineStyle.Visible, true, cut);
            if (!helical)
            {
                view.Section(below);
                view.Poly(LineStyle.Visible, true, below);
            }
            else
            {
                if (bore <= 0)
                {
                    view.Line(LineStyle.Visible, 0, 0, total, 0);
                }

                // Down to the right for a right hand, seen from this side
                var slope = -Math.Tan(s.Helix) * Math.Sign(s.Twist);
                var half = Math.Min(0.3 * width, 0.25 * s.TipRadius / Math.Max(Math.Abs(slope), 0.01));
                var middle = -(bore + s.TipRadius) / 2;
                var apart = 2 / view.Scale; // one above the other: shallow lines side by side would run together
                foreach (var offset in new[] { -apart, 0.0, apart })
                {
                    var centre = width / 2;
                    view.Line(LineStyle.Thin, centre - half, middle + offset - (slope * half), centre + half, middle + offset + (slope * half));
                }
            }

            view.Poly(LineStyle.Visible, true, outline);
            view.Mirrored(LineStyle.Centre, (0, s.PitchRadius), (width, s.PitchRadius));
            view.CentreLine(0, 0, total, 0);

            view.Vertical(-s.TipRadius, 0, s.TipRadius, 0, -9, "Ø" + F(2 * s.TipRadius));
            view.Horizontal(0, -s.TipRadius, width, -s.TipRadius, 9, F(width));
            if (hasHub)
            {
                view.Horizontal(0, -s.TipRadius, total, -hub, 19, F(total));
            }

            Diameters(view, total, bore, hasHub ? hub : 0);
        });

        return [end, side];
    }

    /// <summary>Bore and hub diameters, right of the side view.</summary>
    private static void Diameters(View view, double right, double bore, double hub)
    {
        var offset = 9.0;
        if (bore > 0)
        {
            var text = "Ø" + F(2 * bore);
            view.Vertical(-bore, right, bore, right, offset, text);
            offset = View.Clearance(offset, text) + (SheetBuilder.TextWidth(text, View.TextSize) / 2) + 5;
        }

        if (hub > 0)
        {
            view.Vertical(-hub, right, hub, right, offset, "Ø" + F(2 * hub));
        }
    }

    // ---------------------------------------------------------------- ring

    private static ViewPlan[] Ring(GearEvaluation e)
    {
        var (s, form, width) = (e.Sizes, e.Sizes.Form!, e["width"]);
        var (inner, root, outer) = (s.TipRadius, s.RootRadius, s.OutsideRadius);

        var end = new ViewPlan(view =>
        {
            view.Circle(LineStyle.Visible, 0, 0, outer);
            view.Poly(LineStyle.Visible, true, End(form.Outline()));
            view.Circle(LineStyle.Centre, 0, 0, s.PitchRadius);
            view.CentreMarks(outer);
        });

        var side = new ViewPlan(view =>
        {
            (double U, double V)[] cut = [(0, root), (0, outer), (width, outer), (width, root)];
            (double U, double V)[] below = [.. cut.Select(p => (p.U, -p.V))];
            view.Section(cut);
            view.Section(below);
            view.Poly(LineStyle.Visible, true, cut);
            view.Poly(LineStyle.Visible, true, below);
            view.Poly(LineStyle.Visible, true, (0, -outer), (width, -outer), (width, outer), (0, outer));
            view.Mirrored(LineStyle.Visible, (0, inner), (width, inner));
            view.Mirrored(LineStyle.Centre, (0, s.PitchRadius), (width, s.PitchRadius));
            view.CentreLine(0, 0, width, 0);

            view.Vertical(-outer, 0, outer, 0, -9, "Ø" + F(2 * outer));
            view.Vertical(-inner, width, inner, width, 9, "Ø" + F(2 * inner));
            view.Horizontal(0, -outer, width, -outer, 9, F(width));
        });

        return [end, side];
    }

    // ---------------------------------------------------------------- worm

    private static ViewPlan[] Worm(GearEvaluation e)
    {
        var (s, form, length, m) = (e.Sizes, e.Sizes.Form!, e["length"], e["module"]);
        var bore = e["bore"] / 2;
        var hand = Math.Sign(s.Twist);
        var slope = Math.Tan(e["pressureAngle"] * Math.PI / 180);

        // The radius of the thread's surface at a place along the worm, on the side at this angle
        double Radius(double angle, double z)
        {
            var from = Math.Abs(Math.IEEERemainder(angle - (s.Twist * z / length), form.Pitch));
            var r = s.PitchRadius + ((0.5 - (from * form.Count / Math.PI)) * Math.PI * m / (2 * slope));
            return Math.Clamp(r, s.RootRadius, s.TipRadius);
        }

        var end = new ViewPlan(view =>
        {
            view.Poly(LineStyle.Visible, true, End(form.Outline()));
            view.Circle(LineStyle.Centre, 0, 0, s.PitchRadius);
            if (bore > 0)
            {
                view.Circle(LineStyle.Visible, 0, 0, bore);
            }

            view.CentreMarks(s.TipRadius);
        });

        var side = new ViewPlan(view =>
        {
            var steps = (int)Math.Ceiling(length / (Math.PI * m) * 48);
            var top = Enumerable.Range(0, steps + 1).Select(i => length * i / steps)
                .Select(z => (U: z, V: Radius(Math.PI / 2, z)));
            var bottom = Enumerable.Range(0, steps + 1).Select(i => length * (steps - i) / steps)
                .Select(z => (U: z, V: -Radius(3 * Math.PI / 2, z)));
            view.Poly(LineStyle.Visible, true, [.. top, .. bottom]);

            // Crest and root edges across the front, drawn straight from the top outline to the bottom one
            foreach (var radius in new[] { s.TipRadius, s.RootRadius })
            {
                var corner = form.HalfAngle(radius);
                foreach (var side in new[] { -1.0, 1.0 })
                {
                    for (var k = -2 * form.Count * 32; k <= 2 * form.Count * 32; k++)
                    {
                        var from = hand * s.Lead / (2 * Math.PI) * ((Math.PI / 2) - (side * corner) - (k * form.Pitch));
                        Across(view, from, radius, from + (hand * s.Lead / 2), -radius, length);
                    }
                }
            }

            view.Mirrored(LineStyle.Centre, (0, s.PitchRadius), (length, s.PitchRadius));
            if (bore > 0)
            {
                view.Mirrored(LineStyle.Hidden, (0, bore), (length, bore));
            }

            view.CentreLine(0, 0, length, 0);
            view.Vertical(-s.TipRadius, 0, s.TipRadius, 0, -9, "Ø" + F(2 * s.TipRadius));
            view.Horizontal(0, -s.TipRadius, length, -s.TipRadius, 9, F(length));
            Diameters(view, length, bore, 0);
        });

        return [end, side];
    }

    /// <summary>A line kept to the part of it between the two end faces.</summary>
    private static void Across(View view, double u1, double v1, double u2, double v2, double length)
    {
        if (Math.Max(u1, u2) <= 0 || Math.Min(u1, u2) >= length)
        {
            return;
        }

        (double U, double V) At(double u) => (u, v1 + ((v2 - v1) * (u - u1) / (u2 - u1)));
        var (a, b) = (At(Math.Clamp(u1, 0, length)), At(Math.Clamp(u2, 0, length)));
        view.Line(LineStyle.Visible, a.U, a.V, b.U, b.V);
    }

    // ---------------------------------------------------------------- worm wheel

    private static ViewPlan[] Wheel(GearEvaluation e)
    {
        var (s, form, width) = (e.Sizes, e.Sizes.Form!, e["width"]);
        var (bore, hub, hubLength) = (e["bore"] / 2, e["hubDiameter"] / 2, e["hubLength"]);
        var face = GearRecipe.WheelRadius(s, width, 0);
        var worm = e["diameter"] / 2;

        var end = new ViewPlan(view =>
        {
            // The teeth as they meet the near face
            view.Poly(LineStyle.Visible, true, End(form.Outline().Select(p =>
            {
                var r = Math.Sqrt((p.X * p.X) + (p.Y * p.Y));
                var scale = Math.Min(1, face / r);
                return new PlanePoint(p.X * scale, p.Y * scale);
            })));
            if (s.OutsideRadius > face + 1e-6)
            {
                view.Circle(LineStyle.Visible, 0, 0, s.OutsideRadius);
            }

            view.Circle(LineStyle.Centre, 0, 0, s.PitchRadius);
            if (bore > 0)
            {
                view.Circle(LineStyle.Visible, 0, 0, bore);
            }

            view.CentreMarks(s.OutsideRadius);
        });

        var side = new ViewPlan(view =>
        {
            var hasHub = hub > 0 && hubLength > 0;
            var total = width + (hasHub ? hubLength : 0);
            (double U, double V)[] rim = [.. Enumerable.Range(0, 97).Select(i => width * i / 96)
                .Select(z => (z, GearRecipe.WheelRadius(s, width, z)))];
            (double U, double V)[] back = hasHub ? [(width, hub), (total, hub), (total, bore)] : [(width, bore)];
            (double U, double V)[] outline = [(0, bore), .. rim, .. back];
            (double U, double V)[] cut = [(0, bore), (0, s.RootRadius), (width, s.RootRadius), .. back];
            foreach (var sign in new[] { 1.0, -1.0 })
            {
                (double U, double V)[] hatched = [.. cut.Select(p => (p.U, sign * p.V))];
                view.Section(hatched);
                view.Poly(LineStyle.Visible, true, hatched);
                view.Poly(LineStyle.Visible, true, [.. outline.Select(p => (p.U, sign * p.V))]);

                // The pitch surface wraps round the worm
                view.Poly(LineStyle.Centre, false, [.. Enumerable.Range(0, 49).Select(i => width * i / 48).Select(z =>
                {
                    var across = Math.Min(Math.Abs(z - (width / 2)), worm);
                    return (z, sign * (s.CentreDistance - Math.Sqrt((worm * worm) - (across * across))));
                })]);
            }

            view.CentreLine(0, 0, total, 0);
            view.Vertical(-s.OutsideRadius, 0, s.OutsideRadius, 0, -9, "Ø" + F(2 * s.OutsideRadius));
            view.Horizontal(0, -s.OutsideRadius, width, -s.OutsideRadius, 9, F(width));
            if (hasHub)
            {
                view.Horizontal(0, -s.OutsideRadius, total, -hub, 19, F(total));
            }

            Diameters(view, total, bore, hasHub ? hub : 0);
        });

        return [end, side];
    }

    // ---------------------------------------------------------------- rack

    private static ViewPlan[] Rack(GearEvaluation e)
    {
        var (m, length, width, height) = (e["module"], e["length"], e["width"], e["height"]);
        var middle = m - (height / 2); // of its height, from the pitch line
        var pitch = Math.PI * m;
        var count = (int)Math.Floor((length / pitch) + 1e-9);
        var (top, root, back) = (m - middle, (-1.25 * m) - middle, -height / 2);

        var end = new ViewPlan(view =>
        {
            view.Poly(LineStyle.Visible, true, (0, back), (width, back), (width, top), (0, top));
            view.Line(LineStyle.Visible, 0, root, width, root);
            view.CentreLine(0, -middle, width, -middle);
            view.Horizontal(0, back, width, back, 9, F(width));
        });

        var front = new ViewPlan(view =>
        {
            (double U, double V)[] outline = [.. SketchGeometry.Outline(GearRecipe.RackOutline(e)).Select(p => (p.X, p.Y - middle))];
            view.Poly(LineStyle.Visible, true, outline);
            view.CentreLine(-length / 2, -middle, length / 2, -middle);

            view.Horizontal(-length / 2, back, length / 2, back, 9, F(length));
            var first = (-count * pitch / 2) + (pitch / 2); // the centre of the first tooth
            view.Vertical(back, length / 2, top, -first, 9, F(height));
            if (count >= 2)
            {
                view.Horizontal(first, top, first + pitch, top, -8, F(pitch));
            }
        });

        return [end, front];
    }
}
