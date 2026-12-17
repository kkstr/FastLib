using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Bearings;

/// <summary>
/// The macro's simplified envelope: one solid ring from d to D with its four corners rounded. Axis = model Y,
/// centred on the origin. With more detail asked for, <see cref="BearingDetail"/> builds it instead.
/// </summary>
public static class BearingRecipe
{
    /// <param name="internals">Whether the CAD system can build balls and rollers (higher detail only).</param>
    public static PartRecipe Build(BearingEvaluation evaluation, bool internals = true)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (!evaluation.IsValid)
        {
            throw new ArgumentException("The bearing is not valid: " + string.Join(" ", evaluation.Problems), nameof(evaluation));
        }

        if (evaluation.Detailed)
        {
            return BearingDetail.Build(evaluation, internals).Model.Recipe;
        }

        var ri = evaluation.Bore / 2;
        var ro = evaluation.Outside / 2;
        var h = evaluation.Width / 2;
        var envelope = Ring("Bearing Envelope", ri, ro, h, evaluation.CornerRadius);

        return new PartRecipe(
            evaluation.Designation,
            [
                envelope,
                // Bore plus the inner ring (shaft washer) face; outside diameter plus the outer ring face.
                new MateReference("Shaft", -h, ri, MateAlignment.AntiAligned) { CylinderFirst = true },
                new MateReference("Housing", -h, ro, MateAlignment.AntiAligned) { CylinderFirst = true },
            ],
            evaluation.Properties,
            new ExpectedGeometry(envelope.Volume(), envelope.Bounds(PartAxis.Y)),
            evaluation.Material)
        {
            FileStem = evaluation.FileStem,
            Axis = PartAxis.Y,
        };
    }

    /// <summary>A rectangular section from radius ri to ro and -h to h, corners rounded to r.</summary>
    private static RevolveProfile Ring(string name, double ri, double ro, double h, double r)
    {
        if (r <= 0)
        {
            return new RevolveProfile(name, [new(-h, ri), new(h, ri), new(h, ro), new(-h, ro)]);
        }

        // The point halfway round each corner: out from the corner's centre by r at 45 degrees.
        var out45 = r * Math.Sqrt(0.5);
        ProfilePoint Mid(double z, double radius, int zSide, int radiusSide) =>
            new(z + (zSide * out45), radius + (radiusSide * out45));
        return new RevolveProfile(name,
            [
                new(-h + r, ri), new(h - r, ri),
                new(h, ri + r), new(h, ro - r),
                new(h - r, ro), new(-h + r, ro),
                new(-h, ro - r), new(-h, ri + r),
            ],
            Arcs:
            [
                new ProfileArc(1, Mid(h - r, ri + r, 1, -1)),
                new ProfileArc(3, Mid(h - r, ro - r, 1, 1)),
                new ProfileArc(5, Mid(-h + r, ro - r, -1, 1)),
                new ProfileArc(7, Mid(-h + r, ri + r, -1, -1)),
            ]);
    }
}
