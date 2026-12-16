namespace FastenerStudio.Core.Recipes;

/// <summary>A point in the model XY plane, mm.</summary>
public readonly record struct PlanePoint(double X, double Y);

/// <summary>
/// Closed polygon in the model XY plane extruded along Z from <see cref="ZStart"/> to <see cref="ZEnd"/>.
/// The last point joins back to the first. Boss when <see cref="IsCut"/> is false. An optional round hole
/// of <see cref="HoleRadiusMm"/> on the Z axis runs through it (a nut bore).
/// </summary>
public sealed record ExtrudeProfile(string Name, IReadOnlyList<PlanePoint> Points, double ZStart, double ZEnd, bool IsCut = false,
    double HoleRadiusMm = 0)
    : RecipeOperation(Name)
{
    private const double MinLengthMm = 1e-6;

    public override IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (Points.Count < 3)
        {
            errors.Add("An extrude profile needs at least 3 points.");
            return errors;
        }

        if (Points.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y)) || !double.IsFinite(ZStart) || !double.IsFinite(ZEnd))
        {
            errors.Add("Extrude values must be finite numbers.");
            return errors;
        }

        if (Math.Abs(ZEnd - ZStart) < MinLengthMm)
        {
            errors.Add("Extrude depth is zero.");
        }

        if (Math.Abs(SignedArea()) < MinLengthMm * MinLengthMm)
        {
            errors.Add("The profile encloses no area.");
        }

        if (HoleRadiusMm < 0 || (HoleRadiusMm > 0 && HoleRadiusMm >= InscribedRadius()))
        {
            errors.Add("The hole must fit inside the profile.");
        }

        return errors;
    }

    public double SignedArea()
    {
        double sum = 0;
        for (var i = 0; i < Points.Count; i++)
        {
            var p = Points[i];
            var q = Points[(i + 1) % Points.Count];
            sum += (p.X * q.Y) - (q.X * p.Y);
        }

        return sum / 2;
    }

    /// <summary>Distance from the Z axis to the nearest polygon edge.</summary>
    public double InscribedRadius()
    {
        var min = double.MaxValue;
        for (var i = 0; i < Points.Count; i++)
        {
            var p = Points[i];
            var q = Points[(i + 1) % Points.Count];
            var len = Math.Sqrt(Math.Pow(q.X - p.X, 2) + Math.Pow(q.Y - p.Y, 2));
            min = Math.Min(min, Math.Abs((p.X * q.Y) - (q.X * p.Y)) / len);
        }

        return min;
    }

    /// <summary>Regular hexagon centred on the Z axis with one corner on +X.</summary>
    public static IReadOnlyList<PlanePoint> Hexagon(double acrossFlatsMm)
    {
        var rCorner = acrossFlatsMm / Math.Sqrt(3);
        return [.. Enumerable.Range(0, 6).Select(i =>
        {
            var a = i * Math.PI / 3;
            return new PlanePoint(rCorner * Math.Cos(a), rCorner * Math.Sin(a));
        })];
    }
}
