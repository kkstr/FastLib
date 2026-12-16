using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Fasteners;

/// <summary>
/// Socket set screw as a CAD-neutral recipe. Axis = model Z, as the macro builds it: the point end is at
/// z = 0 and the socket end at z = -L. Build order: body -> socket -> thread -> socket-end chamfer -> point ->
/// (cosmetic thread) -> mate reference (flush socket end).
/// </summary>
public static class SetScrewRecipe
{
    private const double Clear = 0.1;     // how far cut profiles reach past the face they cut
    private const double CupSlope = 0.6;  // cup recess depth / radius

    public static PartRecipe Build(FastenerEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (!evaluation.IsValid)
        {
            throw new ArgumentException("The fastener has problems: " + string.Join(" ", evaluation.Problems));
        }

        var spec = evaluation.Set ?? throw new ArgumentException("Not a set screw.", nameof(evaluation));
        var d = spec.D;
        var r = d / 2;
        var end = -spec.Length; // socket end
        var minor = MetricData.ExternalMinorDiameter(d, spec.Pitch);
        var callout = HexFasteners.ThreadCallout(spec);

        var ops = new List<RecipeOperation>
        {
            new RevolveProfile("Body", [new(end, 0), new(0, 0), new(0, r), new(end, r)]),
            new ExtrudeProfile("Socket", ExtrudeProfile.Hexagon(spec.SocketAcrossFlats), end, end + spec.SocketDepth, IsCut: true),
        };

        if (spec.ThreadMode == ThreadMode.Modelled)
        {
            // Full length, running one pitch out past the point end so it doesn't stop short.
            ops.Add(new ThreadFeature("Thread", ThreadKind.Modelled, External: true, spec.Size.Label, callout,
                d, minor, spec.Pitch, spec.LeftHand, StartZ: end, EndZ: 0, BoundingFaceZ: 0, OverrunMm: spec.Pitch));
        }

        ops.Add(HexHeadRecipe.ChamferEnd("Socket End Chamfer", end, outward: -1, r, spec.EndChamfer));
        ops.AddRange(Point(spec));

        if (spec.ThreadMode == ThreadMode.Cosmetic)
        {
            ops.Add(new ThreadFeature("Cosmetic Thread", ThreadKind.Cosmetic, External: true, spec.Size.Label, callout + " - 6g",
                d, minor, spec.Pitch, spec.LeftHand, StartZ: end + spec.EndChamfer, EndZ: -spec.PointLength, BoundingFaceZ: 0));
        }

        ops.Add(new MateReference("Fastener", SeatingFaceZ: end, CylinderRadiusMm: r, MateAlignment.Any));

        return new PartRecipe(evaluation.Description, ops, evaluation.Properties, Expected(spec), spec.Material);
    }

    /// <summary>The cuts that shape the point at z = 0.</summary>
    private static IEnumerable<RevolveProfile> Point(SetScrewSpec spec)
    {
        var d = spec.D;
        var r = d / 2;
        switch (spec.Type.Point)
        {
            case SetPoint.Flat:
                yield return HexHeadRecipe.ChamferEnd("Flat Point", 0, outward: 1, r, (d - spec.PointDiameter) / 2);
                break;
            case SetPoint.Cone:
                yield return HexHeadRecipe.ChamferEnd("Cone Point", 0, outward: 1, r, spec.PointLength);
                break;
            case SetPoint.Dog:
                var rp = spec.PointDiameter / 2;
                var z = spec.DogLength;
                var outer = r + 1 + (0.5 * r);
                yield return new RevolveProfile("Dog Point",
                    [new(Clear, rp), new(-z, rp), new(-(z + outer - rp), outer), new(Clear, outer)], IsCut: true);
                break;
            default: // cup
                yield return HexHeadRecipe.ChamferEnd("Cup Point Bevel", 0, outward: 1, r, (d - spec.CupDiameter) / 2);
                var (cupR, cupH) = Cup(spec);
                yield return new RevolveProfile("Cup Point",
                    [new(Clear, 0), new(Clear, cupR + (Clear / CupSlope)), new(-cupH, 0)], IsCut: true);
                break;
        }
    }

    private static (double Radius, double Depth) Cup(SetScrewSpec spec)
    {
        var radius = 0.75 * spec.CupDiameter / 2;
        return (radius, CupSlope * radius);
    }

    /// <summary>Extents always; volume except with a modelled thread (or a custom socket wide enough to run
    /// into the socket-end chamfer).</summary>
    public static ExpectedGeometry Expected(SetScrewSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var r = spec.D / 2;
        var bounds = new Box3(-r, -r, -spec.Length, r, r, 0);
        var socketInsideChamfer = spec.SocketAcrossFlats / Math.Sqrt(3) <= r - spec.EndChamfer;
        double? volume = null;
        if (spec.ThreadMode != ThreadMode.Modelled && socketInsideChamfer)
        {
            var s = spec.SocketAcrossFlats;
            volume = (Math.PI * r * r * spec.Length)
                - (Math.Sqrt(3) / 2 * s * s * spec.SocketDepth)
                - Ring(r, spec.EndChamfer)
                - PointVolume(spec);
        }

        return new ExpectedGeometry(volume, bounds);
    }

    /// <summary>Volume removed by the point shape.</summary>
    private static double PointVolume(SetScrewSpec spec)
    {
        var d = spec.D;
        var r = d / 2;
        switch (spec.Type.Point)
        {
            case SetPoint.Flat:
                return Ring(r, (d - spec.PointDiameter) / 2);
            case SetPoint.Cone:
                return Ring(r, spec.PointLength);
            case SetPoint.Dog:
                var rp = spec.PointDiameter / 2;
                return (Math.PI * ((r * r) - (rp * rp)) * spec.DogLength) + Ring(r, r - rp);
            default:
                var (cupR, cupH) = Cup(spec);
                return Ring(r, (d - spec.CupDiameter) / 2) + (Math.PI * cupR * cupR * cupH / 3);
        }
    }

    /// <summary>Volume of the 45 degree ring removed from the end of a cylinder of radius r, c deep.</summary>
    private static double Ring(double r, double c) =>
        Math.PI * ((r * r * c) - ((Math.Pow(r, 3) - Math.Pow(r - c, 3)) / 3));
}
