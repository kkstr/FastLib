using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Fasteners;

/// <summary>
/// Hex nut as a recipe (port of the macro's BuildNut). Bearing face at z = 0, nut to +Z, bore = D1.
/// Modelled thread: the blank overhangs one pitch at each end, the thread runs end to end, then both
/// ends are trimmed, so the thread ends cleanly at the faces. Then flange, chamfers, washer face and the
/// 120° countersinks that clip the thread ends; a cosmetic thread goes last, between the countersinks.
/// A lock nut (ISO 7040) also has a collar ring above the hex, one countersink (bearing side), rounded
/// collar edges and, as a second body, the nylon insert, which grips inside the bore.
/// </summary>
public static class NutRecipe
{
    private static readonly SeparateBody Nylon = new("Nylon 6/10", 0.1, 0.35, 0.9); // blue, as the macro
    public static PartRecipe Build(FastenerEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (!evaluation.IsValid || evaluation.Spec is not NutSpec spec)
        {
            throw new ArgumentException("Not a valid nut: " + string.Join(" ", evaluation.Problems), nameof(evaluation));
        }

        var rBore = spec.BoreDiameter / 2;
        var rCorner = spec.AcrossFlats / Math.Sqrt(3);
        var hex = ExtrudeProfile.Hexagon(spec.AcrossFlats);
        var modelled = spec.ThreadMode == ThreadMode.Modelled;
        var ext = modelled ? spec.Pitch : 0;
        var m = spec.Height;
        var callout = HexFasteners.ThreadCallout(spec);

        var ops = new List<RecipeOperation> { new ExtrudeProfile("Nut", hex, 0, m + ext, HoleRadiusMm: rBore) };
        if (modelled)
        {
            ops.Add(new ExtrudeProfile("Nut Overhang", hex, 0, -ext, HoleRadiusMm: rBore));
            ops.Add(new ThreadFeature("Thread", ThreadKind.Modelled, External: false, spec.Size.Label, callout,
                spec.BoreDiameter, spec.D, spec.Pitch, spec.LeftHand, StartZ: -ext, EndZ: m + ext, BoundingFaceZ: m + ext));
            ops.Add(TrimEnd("Trim Top", m, 1, ext, rCorner + 1));
            ops.Add(TrimEnd("Trim Bearing Side", 0, -1, ext, rCorner + 1));
        }

        if (spec.HasFlange)
        {
            // Ring kept clear of the thread (inner radius 0.55 d, as in the macro)
            var rIn = 0.55 * spec.D;
            var rf = spec.FlangeDiameter / 2;
            ops.Add(new RevolveProfile("Flange", [new(0, rIn), new(spec.FlangeThickness, rIn), new(spec.FlangeThickness, rf), new(0, rf)]));
        }

        if (spec.HasInsert)
        {
            var (rIn, rOut) = (spec.CounterboreRadius, spec.CollarRadius);
            ops.Add(new RevolveProfile("Collar", [new(0, rIn), new(spec.OverallHeight, rIn), new(spec.OverallHeight, rOut), new(0, rOut)]));
        }

        if (spec.ChamferOn)
        {
            var r0 = spec.ChamferFaceFactor * spec.AcrossFlats / 2;
            ops.Add(HexHeadRecipe.FaceChamfer("Nut Chamfer 1", m, 1, r0, rCorner, spec.ChamferAngleDeg));
            if (HexNuts.ChamferedSides(spec) == 2)
            {
                ops.Add(HexHeadRecipe.FaceChamfer("Nut Chamfer 2", 0, -1, r0, rCorner, spec.ChamferAngleDeg));
            }
        }

        if (spec.WasherFaceOn)
        {
            // Cuts the hex corners back to a disc of dw for a small height on the bearing side
            var h = HexNuts.WasherFaceHeight(spec.D);
            const double e = 0.1;
            var rb = rCorner + 0.5;
            var rw = spec.WasherFaceDiameter / 2;
            ops.Add(new RevolveProfile("Washer Face", [new(-e, rw), new(-e, rb), new(h, rb), new(h, rw)], IsCut: true));
        }

        var csDepth = HexNuts.CountersinkDepth(spec);
        if (spec.CountersinkOn)
        {
            if (!spec.HasInsert)
            {
                ops.Add(BoreCountersink("Countersink 2", m, 1, spec)); // the nylon covers the top end
            }

            ops.Add(BoreCountersink("Countersink 1", 0, -1, spec));
        }

        if (spec.ThreadMode == ThreadMode.Cosmetic)
        {
            var start = spec.CountersinkOn ? csDepth : 0;
            var end = m - (spec.CountersinkOn && !spec.HasInsert ? csDepth : 0);
            ops.Add(new ThreadFeature("Cosmetic Thread", ThreadKind.Cosmetic, External: false, spec.Size.Label, callout + " - 6H",
                spec.BoreDiameter, spec.D, spec.Pitch, spec.LeftHand, StartZ: start, EndZ: end, BoundingFaceZ: m));
        }

        if (spec.HasInsert)
        {
            var (top, rf) = (spec.OverallHeight, CollarRound(spec));
            ops.Add(HexHeadRecipe.RoundEdge("Collar Outer Round", top, spec.CollarRadius, rf, isOuter: true));
            ops.Add(HexHeadRecipe.RoundEdge("Collar Inner Round", top, spec.CounterboreRadius, rf, isOuter: false));
            var (rIn, rOut) = (InsertBoreRadius(spec), spec.CounterboreRadius);
            ops.Add(new RevolveProfile("Nylon Insert", [new(m, rIn), new(m, rOut), new(top, rOut), new(top, rIn)], Body: Nylon));
        }

        ops.Add(new MateReference("Fastener", SeatingFaceZ: 0, CylinderRadiusMm: rBore, MateAlignment.AntiAligned));
        return new PartRecipe(evaluation.Description, ops, evaluation.Properties, Expected(spec), spec.Material);
    }

    /// <summary>Extents always; volume when exact (no modelled thread, chamfers, washer face or countersinks).</summary>
    public static ExpectedGeometry Expected(NutSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var rCorner = spec.AcrossFlats / Math.Sqrt(3);
        var rf = spec.FlangeDiameter / 2;
        var xMax = Math.Max(rCorner, rf);
        var yMax = Math.Max(spec.AcrossFlats / 2, rf);
        var bounds = new Box3(-xMax, -yMax, 0, xMax, yMax, spec.HasInsert ? spec.OverallHeight : spec.Height);

        double? volume = null;
        var flangeExact = !spec.HasFlange || rf >= rCorner;
        if (spec.ThreadMode != ThreadMode.Modelled && !spec.ChamferOn && !spec.WasherFaceOn && !spec.CountersinkOn && flangeExact)
        {
            var hexArea = Math.Sqrt(3) / 2 * spec.AcrossFlats * spec.AcrossFlats;
            var rBore = spec.BoreDiameter / 2;
            var v = (hexArea - (Math.PI * rBore * rBore)) * spec.Height;
            if (spec.HasFlange)
            {
                v += ((Math.PI * rf * rf) - hexArea) * spec.FlangeThickness;
            }

            if (spec.HasInsert)
            {
                v += CollarVolume(spec);
            }

            volume = v;
        }

        return new ExpectedGeometry(volume, bounds, spec.HasInsert ? 2 : 1);
    }

    /// <summary>Radius of the rounds on the collar's top edges (macro: 0.3 of its height, at most 0.4 of its wall).</summary>
    private static double CollarRound(NutSpec spec) =>
        Math.Min(0.3 * (spec.OverallHeight - spec.Height), 0.4 * (spec.CollarRadius - spec.CounterboreRadius));

    /// <summary>The nylon stands a little proud of the bore, to grip the thread.</summary>
    private static double InsertBoreRadius(NutSpec spec) => 0.95 * spec.BoreDiameter / 2;

    /// <summary>What a lock nut has above the hex: rounded collar ring plus nylon ring.</summary>
    private static double CollarVolume(NutSpec spec)
    {
        var height = spec.OverallHeight - spec.Height;
        var (rOut, rCb, rIn) = (spec.CollarRadius, spec.CounterboreRadius, InsertBoreRadius(spec));
        var rf = CollarRound(spec);
        var area = (1 - (Math.PI / 4)) * rf * rf;                          // square corner less quarter circle
        var inset = rf * (10 - (3 * Math.PI)) / (3 * (4 - Math.PI));       // its centroid, in from the edge
        var rounds = 2 * Math.PI * area * ((rOut - inset) + (rCb + inset)); // Pappus, both edges
        return (Math.PI * ((rOut * rOut) - (rCb * rCb)) * height) - rounds
            + (Math.PI * ((rCb * rCb) - (rIn * rIn)) * height);
    }

    /// <summary>Removes the slab beyond a face: from zFace outward by depth + margin, radius 0 to rb.</summary>
    private static RevolveProfile TrimEnd(string name, double zFace, int outward, double depth, double rb)
    {
        const double e = 0.1;
        var zOut = zFace + (outward * (depth + e));
        return new RevolveProfile(name, [new(zFace, 0), new(zFace, rb), new(zOut, rb), new(zOut, 0)], IsCut: true);
    }

    /// <summary>120° cone opening from the bore to 1.05 d at the face (port of BoreCountersink).</summary>
    private static RevolveProfile BoreCountersink(string name, double zFace, int outward, NutSpec spec)
    {
        const double e = 0.1;
        var rCs = 1.05 * spec.D / 2;
        var rBore = spec.BoreDiameter / 2;
        var rIn = 0.8 * rBore;
        var slope = HexNuts.CountersinkDepth(spec) / (rCs - rBore);
        return new RevolveProfile(name,
        [
            new(zFace + (outward * e), rCs + (e / slope)),
            new(zFace + (outward * e), rIn),
            new(zFace - (outward * (rCs - rIn) * slope), rIn),
        ], IsCut: true);
    }
}
