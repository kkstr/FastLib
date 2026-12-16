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
        var shaft = e.Type!.Kind == MiscKind.ShaftCirclip;
        var side = shaft ? 1.0 : -1.0;            // which way the ring stands from its groove edge
        var (rb, a, b, d5) = (e["d3"] / 2, e["a"], e["b"], e["d5"]);
        var lugMid = rb + (side * a / 2);          // radius of the hole centres
        var lugHalfWidth = d5;                     // the lug is twice as wide as its hole
        var gap = Math.Max(0.5, 0.4 * a);          // the opening between the lugs
        var g = gap / 2 / lugMid;                  // half the opening, radians
        var lambda = 2 * lugHalfWidth / lugMid;    // angle of one lug

        // The free edge: a circle off-centre along Y, b from the groove edge at the top, NarrowEnd * b at the bottom
        var w0 = NarrowEnd * b;
        var centreY = side * (b - w0) / 2;
        var radius = rb + (side * (b + w0) / 2);

        const double down = -Math.PI / 2;
        PlanePoint Polar(double r, double angle) => new(r * Math.Cos(angle), r * Math.Sin(angle));
        PlanePoint OnFreeEdge(double angle)
        {
            var sin = Math.Sin(angle);
            var t = (centreY * sin) + Math.Sqrt((centreY * centreY * sin * sin) - (centreY * centreY) + (radius * radius));
            return Polar(t, angle);
        }

        var tip = rb + (side * a);
        var (rightIn, rightOut) = (down + g, down + g + lambda);
        var (leftIn, leftOut) = (down - g, down - g - lambda);
        var p1 = Polar(rb, rightIn);
        var p2 = Polar(tip, rightIn);
        var p3 = Polar(tip, rightOut);
        var p4 = OnFreeEdge(rightOut);
        var p5 = OnFreeEdge(leftOut);
        var p6 = Polar(tip, leftOut);
        var p7 = Polar(tip, leftIn);
        var p8 = Polar(rb, leftIn);
        SketchLoop outline = new(
        [
            new SketchLineCurve(p1, p2),
            new SketchArcCurve(p2, p3, Polar(tip, down + g + (lambda / 2))),
            new SketchLineCurve(p3, p4),
            new SketchArcCurve(p4, p5, new PlanePoint(0, centreY + radius)),
            new SketchLineCurve(p5, p6),
            new SketchArcCurve(p6, p7, Polar(tip, down - g - (lambda / 2))),
            new SketchLineCurve(p7, p8),
            new SketchArcCurve(p8, p1, new PlanePoint(0, rb)),
        ]);
        return new ExtrudeSketch("Circlip", [
            outline,
            new SketchLoop([new SketchCircleCurve(Polar(lugMid, down + g + (lambda / 2)), d5 / 2)]),
            new SketchLoop([new SketchCircleCurve(Polar(lugMid, down - g - (lambda / 2)), d5 / 2)]),
        ], e["s"]);
    }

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
