using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Fasteners;

/// <summary>
/// Hex head screw / bolt as a CAD-neutral recipe. Axis = model Z; the seating face under the head is
/// z = 0, the head grows to +Z and the shank to -Z (as the VBA macro builds it).
/// Build order (from the macro): threaded core first, then the features that should bound it:
/// shank -> thread (+ runout) -> mate step (modelled thread up to the head) -> tip chamfer -> head ->
/// flange (ISO 4162) -> head chamfer -> mate reference.
/// A cosmetic thread goes after the tip chamfer, starting at the chamfer edge.
/// </summary>
public static class HexHeadRecipe
{
    /// <summary>Full diameter left under the head of a screw threaded right up to it (not in the macro).</summary>
    public const double MateStepMm = 0.1;

    /// <summary>The step stands this far proud of the shank: at exactly the shank radius SOLIDWORKS' thread
    /// surface still clips the circle.</summary>
    public const double MateStepLipMm = 0.01;

    public static PartRecipe Build(FastenerEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (!evaluation.IsValid)
        {
            throw new ArgumentException("The fastener has problems: " + string.Join(" ", evaluation.Problems));
        }

        var spec = evaluation.Spec as HexFastenerSpec
            ?? throw new ArgumentException("Not a screw or bolt.", nameof(evaluation));
        var r = spec.D / 2;
        var ops = Shank(spec);
        ops.Add(new ExtrudeProfile("Head", ExtrudeProfile.Hexagon(spec.AcrossFlats), 0, spec.HeadHeight));
        if (spec.HasFlange)
        {
            var rf = spec.FlangeDiameter / 2;
            ops.Add(new RevolveProfile("Flange", [new(0, 0), new(spec.FlangeThickness, 0), new(spec.FlangeThickness, rf), new(0, rf)]));
        }
        if (spec.HeadChamferOn)
        {
            ops.Add(FaceChamfer("Head Chamfer", spec.HeadHeight, outward: 1,
                spec.ChamferFaceFactor * spec.AcrossFlats / 2, spec.AcrossFlats / Math.Sqrt(3), spec.ChamferAngleDeg));
        }

        ops.Add(new MateReference("Fastener", SeatingFaceZ: 0, CylinderRadiusMm: r, MateAlignment.AntiAligned));

        return new PartRecipe(evaluation.Description, ops, evaluation.Properties, Expected(spec), spec.Material);
    }

    /// <summary>Shank, thread (+ runout) and tip chamfer from z = 0 down to the tip: shared by every screw.</summary>
    internal static List<RecipeOperation> Shank(IScrewSpec spec)
    {
        var d = spec.Size.D;
        var r = d / 2;
        var tipZ = -spec.ShankLength;
        var ops = new List<RecipeOperation>
        {
            new RevolveProfile("Shank", [new(0, 0), new(tipZ, 0), new(tipZ, r), new(0, r)]),
        };

        var minor = MetricData.ExternalMinorDiameter(d, spec.Pitch);
        var callout = HexFasteners.ThreadCallout(spec);
        var threadEndZ = tipZ + spec.ThreadLength;
        if (spec.ThreadMode == ThreadMode.Modelled)
        {
            ops.Add(new ThreadFeature("Thread", ThreadKind.Modelled, External: true, spec.Size.Label, callout,
                d, minor, spec.Pitch, spec.LeftHand, StartZ: tipZ, EndZ: threadEndZ, BoundingFaceZ: 0,
                RunoutDepthMm: spec.IsPartiallyThreaded ? HexFasteners.RunoutDepth(d, spec.Pitch) : 0));

            // A thread this close to the head cuts away the circle the mate reference needs: put it back.
            // (a countersunk screw mates on its flat top instead)
            var reach = threadEndZ + (spec.IsPartiallyThreaded ? HexFasteners.RunoutDepth(d, spec.Pitch) : 0);
            if (reach > -spec.Pitch && spec is not SocketScrewSpec { IsCountersunk: true })
            {
                var rs = r + MateStepLipMm;
                ops.Add(new RevolveProfile("Mate Step", [new(-MateStepMm, 0), new(0, 0), new(0, rs), new(-MateStepMm, rs)]));
            }
        }

        if (spec.TipChamferOn)
        {
            ops.Add(ChamferEnd("Tip Chamfer", tipZ, outward: -1, r, spec.TipChamfer));
        }

        if (spec.ThreadMode == ThreadMode.Cosmetic)
        {
            var start = tipZ + (spec.TipChamferOn ? spec.TipChamfer : 0);
            ops.Add(new ThreadFeature("Cosmetic Thread", ThreadKind.Cosmetic, External: true, spec.Size.Label, callout + " - 6g",
                d, minor, spec.Pitch, spec.LeftHand, StartZ: start, EndZ: threadEndZ, BoundingFaceZ: 0));
        }

        return ops;
    }

    /// <summary>Volume of the plain shank below z = 0, less the 45 degree tip chamfer ring.</summary>
    internal static double ShankVolume(IScrewSpec spec)
    {
        var r = spec.Size.D / 2;
        var v = Math.PI * r * r * spec.ShankLength;
        if (spec.TipChamferOn)
        {
            var c = spec.TipChamfer;
            v -= Math.PI * ((r * r * c) - ((Math.Pow(r, 3) - Math.Pow(r - c, 3)) / 3));
        }

        return v;
    }

    /// <summary>
    /// Extents always; volume only when exact (no modelled thread, whose helix volume is not computed,
    /// and no head chamfer, which cuts the hex corners).
    /// </summary>
    public static ExpectedGeometry Expected(HexFastenerSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var rf = spec.FlangeDiameter / 2;
        var xMax = Math.Max(spec.AcrossFlats / Math.Sqrt(3), rf);
        var yMax = Math.Max(spec.AcrossFlats / 2, rf);
        var bounds = new Box3(-xMax, -yMax, -spec.Length, xMax, yMax, spec.HeadHeight);
        double? volume = null;
        var flangeExact = !spec.HasFlange || rf >= spec.AcrossFlats / Math.Sqrt(3); // flange circle contains the hex
        if (spec.ThreadMode != ThreadMode.Modelled && !spec.HeadChamferOn && flangeExact)
        {
            var hexArea = Math.Sqrt(3) / 2 * spec.AcrossFlats * spec.AcrossFlats;
            var v = ShankVolume(spec) + (hexArea * spec.HeadHeight);
            if (spec.HasFlange)
            {
                v += ((Math.PI * rf * rf) - hexArea) * spec.FlangeThickness;
            }

            volume = v;
        }

        return new ExpectedGeometry(volume, bounds);
    }

    /// <summary>45° chamfer of depth c on the edge where an end face at zFace (outward = ±1 out through it)
    /// meets a cylinder of radius rCyl. Port of the macro's ChamferEnd.</summary>
    internal static RevolveProfile ChamferEnd(string name, double zFace, int outward, double rCyl, double c)
    {
        var e = Math.Min(0.1 * rCyl, 0.5 * (rCyl - c));
        var margin = 1 + (0.5 * rCyl);
        return new RevolveProfile(name,
        [
            new(zFace + (outward * e), rCyl - c - e),
            new(zFace + (outward * e), rCyl + margin),
            new(zFace - (outward * (c + margin)), rCyl + margin),
        ], IsCut: true);
    }

    /// <summary>Rounds the circular edge where a face at zFace (facing +Z) meets a cylinder of radius rEdge:
    /// isOuter when the material is inside the cylinder, false for a bore edge. Port of the macro's RoundEdge.</summary>
    internal static RevolveProfile RoundEdge(string name, double zFace, double rEdge, double rf, bool isOuter)
    {
        const double e = 0.1;
        var side = isOuter ? 1 : -1; // which way is out of the material
        var zc = zFace - rf;         // arc centre
        var rc = rEdge - (side * rf);
        var half = Math.Sqrt(0.5);
        var rPast = rEdge + (side * e / 2);
        return new RevolveProfile(name,
            [new(zFace + e, rc), new(zFace + e, rPast), new(zc, rPast), new(zc, rEdge), new(zFace, rc)],
            IsCut: true,
            Arcs: [new ProfileArc(3, new(zc + (rf * half), rc + (side * rf * half)))]);
    }

    /// <summary>Chamfer round a face at zFace: keeps a flat face of radius r0 and removes everything outside
    /// a cone at angleDeg from the face out to rMax. Port of the macro's FaceChamfer.</summary>
    internal static RevolveProfile FaceChamfer(string name, double zFace, int outward, double r0, double rMax, double angleDeg)
    {
        const double e = 0.1;
        const double margin = 0.5;
        var tan = Math.Tan(angleDeg * Math.PI / 180);
        return new RevolveProfile(name,
        [
            new(zFace + (outward * e), r0 - (e / tan)),
            new(zFace + (outward * e), rMax + margin),
            new(zFace - (outward * (rMax + margin - r0) * tan), rMax + margin),
        ], IsCut: true);
    }
}
