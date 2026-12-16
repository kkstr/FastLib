using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Misc;

/// <summary>
/// The parts of the Misc tab, all about model Z:
/// <list type="bullet">
/// <item>Circlip: flat ring in the XY plane from z = 0 to s, opening towards -Y. The edge that sits in the groove
/// is the circle d3 (inner edge on a shaft ring, outer edge on a bore ring). The ring is widest (b) opposite the
/// opening and narrows towards the lugs, which stand a from that edge and carry the holes d5. The DIN leaves the
/// exact shape to the maker, so this is a simplified one.</item>
/// <item>O-ring: torus, inside diameter d1, section d2, centred on z = 0.</item>
/// <item>Shaft seal: simplified U section, back (air side) face at z = 0, open (oil side) towards +Z.</item>
/// </list>
/// </summary>
public static class MiscRecipe
{
    /// <summary>Opposite the opening the ring is b wide; it would narrow to this share of b at the opening.</summary>
    private const double NarrowEnd = 0.6;

    // The lugs, after a photo of a DIN 471 ring: width at the tip in hole diameters, the taper of their sides
    // from radial, and the fillet radii as shares of how far a lug stands out from the ring
    private const double LugWidth = 1.8;
    private const double Taper = 35 * Math.PI / 180;
    private const double BlendRadius = 1.2;
    private const double CornerRadius = 0.5;
    private const double OpeningRadius = 0.15;

    public static PartRecipe Build(MiscEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (!evaluation.IsValid || evaluation.Type is null)
        {
            throw new ArgumentException("The part is not valid: " + string.Join(" ", evaluation.Problems), nameof(evaluation));
        }

        return evaluation.Type.Kind switch
        {
            MiscKind.ShaftCirclip or MiscKind.BoreCirclip => Circlip(evaluation),
            MiscKind.ORing => ORing(evaluation),
            _ => Seal(evaluation),
        };
    }

    private static PartRecipe Make(MiscEvaluation e, IReadOnlyList<RecipeOperation> ops, ExpectedGeometry expected) =>
        new(e.Designation, ops, e.Properties, expected, e.Material) { FileStem = e.FileStem };

    // ------------------------------------------------------------------ circlips

    /// <summary>The circlip's outline and holes; also used by its drawing.</summary>
    public static ExtrudeSketch CirclipShape(MiscEvaluation e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return CirclipShape(e.Type!.Kind == MiscKind.ShaftCirclip, e["d3"], e["a"], e["b"], e["d5"], e["s"])
            ?? throw new ArgumentException("The lugs don't fit this ring.", nameof(e));
    }

    /// <summary>
    /// The shape for these dimensions, or null when the lugs can't be drawn on the ring. Each lug stands out
    /// from the ring with a tapered side: a large blend where it grows out of the ring, a smaller round on its
    /// outer corner and a slight one at the opening. The radii are shares of how far the lug stands out.
    /// </summary>
    internal static ExtrudeSketch? CirclipShape(bool shaft, double d3, double a, double b, double d5, double s)
    {
        var side = shaft ? 1.0 : -1.0;              // which way the ring stands from its groove edge
        var rb = d3 / 2;
        var lugMid = rb + (side * a / 2);           // radius of the hole centres
        var tip = rb + (side * a);
        var gap = Math.Max(0.5, 0.4 * a);           // the opening between the lugs
        var g = gap / 2 / lugMid;                   // half the opening, radians
        var lambda = LugWidth * d5 / lugMid;        // angle of one lug at its tip
        if (rb <= 0 || lugMid <= 0 || tip <= 0 || g + lambda >= Math.PI / 2)
        {
            return null;
        }

        // The free edge: a circle off-centre along Y, b from the groove edge at the top, NarrowEnd * b at the bottom
        var w0 = NarrowEnd * b;
        var centre = new PlanePoint(0, side * (b - w0) / 2);
        var free = rb + (side * (b + w0) / 2);

        // Right hand side only; the left is its mirror image
        var inner = -(Math.PI / 2) + g;
        var outer = inner + lambda;
        var sin = Math.Sin(outer);
        var edge = (centre.Y * sin) + Math.Sqrt((centre.Y * centre.Y * sin * sin) - (centre.Y * centre.Y) + (free * free));
        var stands = side * (tip - edge);           // how far the lug stands out past the ring
        if (!(stands > 0))
        {
            return null;
        }

        for (var scale = 1.0; scale > 0.05; scale *= 0.8)
        {
            if (RightLug(side, rb, tip, centre, free, inner, outer, scale * stands) is { } right)
            {
                List<SketchCurve> curves =
                [
                    .. right,
                    new SketchArcCurve(SketchGeometry.End(right[^1]), Mirror(SketchGeometry.End(right[^1])), new PlanePoint(0, centre.Y + free)),
                    .. right.AsEnumerable().Reverse().Select(Mirror),
                ];
                var start = SketchGeometry.Start(right[0]);
                curves.Add(new SketchArcCurve(Mirror(start), start, new PlanePoint(0, rb)));

                var hole = Polar(lugMid, inner + (lambda / 2));
                return new ExtrudeSketch("Circlip",
                [
                    new SketchLoop(curves),
                    new SketchLoop([new SketchCircleCurve(hole, d5 / 2)]),
                    new SketchLoop([new SketchCircleCurve(Mirror(hole), d5 / 2)]),
                ], s);
            }
        }

        return null;
    }

    /// <summary>One lug from the inner corner of the opening to where its blend meets the free edge, or null
    /// when fillets of this size don't fit.</summary>
    private static List<SketchCurve>? RightLug(double side, double rb, double tip, PlanePoint centre, double free,
        double inner, double outer, double stands)
    {
        var blend = BlendRadius * stands;
        var corner = CornerRadius * stands;
        var round = OpeningRadius * stands;

        // Slight round between the edge of the opening and the lug's end
        var (u, t) = (Polar(1, inner), Polar(1, inner + (Math.PI / 2)));
        var reach = tip - (side * round);
        if (reach <= round)
        {
            return null;
        }

        var along = Math.Sqrt((reach * reach) - (round * round));
        var roundCentre = Add(u, along, t, round);
        var onGap = Scale(u, along);
        var onTip = Scale(roundCentre, tip / reach);

        // The tapered side, from the lug's outer corner (the sharp point) in towards the ring
        var sharp = Polar(tip, outer);
        var (ou, ot) = (Polar(1, outer), Polar(1, outer + (Math.PI / 2)));
        var down = Add(ou, -side * Math.Cos(Taper), ot, Math.Sin(Taper));
        var intoLug = new PlanePoint(down.Y, -down.X);
        if (Dot(intoLug, ot) > 0)
        {
            intoLug = Scale(intoLug, -1);
        }

        // A fillet touching the side line and a circle: its centre is r off the line and D from the circle's centre
        (PlanePoint Centre, PlanePoint OnLine, PlanePoint OnCircle, double Along)? Touch(PlanePoint c, double radius, double r, double distance, double normal)
        {
            var q = Add(Add(sharp, 1, intoLug, normal * r), 1, c, -1);
            var half = Dot(down, q);
            var disc = (half * half) - Dot(q, q) + (distance * distance);
            if (disc < 0 || distance <= 0)
            {
                return null;
            }

            var at = -half - (side * Math.Sqrt(disc));
            var fillet = Add(Add(sharp, 1, down, at), 1, intoLug, normal * r);
            var onCircle = Add(c, 1, Add(fillet, 1, c, -1), radius / distance);
            return (fillet, Add(sharp, 1, down, at), onCircle, at);
        }

        var origin = new PlanePoint(0, 0);
        if (Touch(origin, tip, corner, tip - (side * corner), 1) is not { } top
            || Touch(centre, free, blend, free + (side * blend), -1) is not { } root
            || top.Along < 0 || root.Along - top.Along < 1e-3 * stands || root.OnCircle.X <= 0
            || Math.Atan2(top.OnCircle.Y, top.OnCircle.X) - Math.Atan2(onTip.Y, onTip.X) < 1e-4)
        {
            return null;
        }

        var start = Polar(rb, inner);
        var middle = (Math.Atan2(onTip.Y, onTip.X) + Math.Atan2(top.OnCircle.Y, top.OnCircle.X)) / 2;
        return
        [
            new SketchLineCurve(start, onGap),
            new SketchArcCurve(onGap, onTip, FilletMid(roundCentre, round, onGap, onTip)),
            new SketchArcCurve(onTip, top.OnCircle, Polar(tip, middle)),
            new SketchArcCurve(top.OnCircle, top.OnLine, FilletMid(top.Centre, corner, top.OnCircle, top.OnLine)),
            new SketchLineCurve(top.OnLine, root.OnLine),
            new SketchArcCurve(root.OnLine, root.OnCircle, FilletMid(root.Centre, blend, root.OnLine, root.OnCircle)),
        ];
    }

    private static PlanePoint Polar(double r, double angle) => new(r * Math.Cos(angle), r * Math.Sin(angle));

    private static PlanePoint Add(PlanePoint p, double i, PlanePoint q, double j) => new((p.X * i) + (q.X * j), (p.Y * i) + (q.Y * j));

    private static PlanePoint Scale(PlanePoint p, double k) => new(p.X * k, p.Y * k);

    private static double Dot(PlanePoint p, PlanePoint q) => (p.X * q.X) + (p.Y * q.Y);

    private static PlanePoint FilletMid(PlanePoint centre, double r, PlanePoint from, PlanePoint to)
    {
        var way = new PlanePoint(from.X + to.X - (2 * centre.X), from.Y + to.Y - (2 * centre.Y));
        return Add(centre, 1, way, r / Math.Sqrt(Dot(way, way)));
    }

    private static PlanePoint Mirror(PlanePoint p) => new(-p.X, p.Y);

    /// <summary>Mirrored in the Y axis and run backwards, so the loop stays joined end to end.</summary>
    private static SketchCurve Mirror(SketchCurve curve) => curve switch
    {
        SketchLineCurve l => new SketchLineCurve(Mirror(l.To), Mirror(l.From)),
        SketchArcCurve a => new SketchArcCurve(Mirror(a.To), Mirror(a.From), Mirror(a.Mid)),
        _ => throw new ArgumentException("Only lines and arcs can be mirrored.", nameof(curve)),
    };

    private static PartRecipe Circlip(MiscEvaluation e)
    {
        var shape = CirclipShape(e);
        return Make(e, [shape], new ExpectedGeometry(shape.Volume(), shape.Bounds()));
    }

    // ------------------------------------------------------------------ O-rings

    /// <summary>The round section, as four quarter arcs.</summary>
    public static RevolveProfile ORingSection(MiscEvaluation e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var r = e["d2"] / 2;
        var centre = (e["d1"] / 2) + r;
        var q = r * Math.Sqrt(0.5);
        return new RevolveProfile("O-ring",
            [new(0, centre - r), new(r, centre), new(0, centre + r), new(-r, centre)],
            Arcs:
            [
                new ProfileArc(0, new(q, centre - q)),
                new ProfileArc(1, new(q, centre + q)),
                new ProfileArc(2, new(-q, centre + q)),
                new ProfileArc(3, new(-q, centre - q)),
            ]);
    }

    private static PartRecipe ORing(MiscEvaluation e)
    {
        var section = ORingSection(e);
        var (r, outer) = (e["d2"] / 2, (e["d1"] / 2) + e["d2"]);
        // Exact: Pappus for a circle, 2π · centre radius · π r²
        var volume = 2 * Math.PI * ((e["d1"] / 2) + r) * Math.PI * r * r;
        return Make(e, [section], new ExpectedGeometry(volume, new Box3(-outer, -outer, -r, outer, outer, r)));
    }

    // ------------------------------------------------------------------ shaft seals

    /// <summary>A U section: outer wall at the bore, back wall on the air side, lip at the shaft.</summary>
    public static RevolveProfile SealSection(MiscEvaluation e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var (ri, ro, b) = (e["d1"] / 2, e["D"] / 2, e["b"]);
        var h = ro - ri;
        var outerWall = Math.Max(0.8, 0.2 * h);
        var lip = Math.Max(0.8, 0.25 * h);
        var back = Math.Max(0.8, 0.3 * b);
        var lipLength = 0.75 * b;
        return new RevolveProfile("Seal",
        [
            new(0, ri), new(lipLength, ri), new(lipLength, ri + lip), new(back, ri + lip),
            new(back, ro - outerWall), new(b, ro - outerWall), new(b, ro), new(0, ro),
        ]);
    }

    private static PartRecipe Seal(MiscEvaluation e)
    {
        var section = SealSection(e);
        var (ri, ro) = (e["d1"] / 2, e["D"] / 2);
        return Make(e,
            [
                section,
                new MateReference("Housing", 0, ro, MateAlignment.AntiAligned) { CylinderFirst = true },
                new MateReference("Shaft", 0, ri, MateAlignment.AntiAligned) { CylinderFirst = true },
            ],
            new ExpectedGeometry(section.Volume(), section.Bounds()));
    }
}
