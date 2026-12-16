namespace FastenerStudio.Core.Recipes;

/// <summary>
/// Closed polygon in the (Z, R) half-plane revolved 360° about model Z.
/// The last point joins back to the first. Boss when <see cref="IsCut"/> is false.
/// </summary>
public sealed record RevolveProfile(string Name, IReadOnlyList<ProfilePoint> Points, bool IsCut = false)
    : RecipeOperation(Name)
{
    private const double MinLengthMm = 1e-6;

    public override IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (Points.Count < 3)
        {
            errors.Add("A revolve profile needs at least 3 points.");
            return errors;
        }

        for (var i = 0; i < Points.Count; i++)
        {
            var p = Points[i];
            if (!double.IsFinite(p.Z) || !double.IsFinite(p.R))
            {
                errors.Add($"Point {i} is not a finite number.");
            }
            else if (p.R < 0)
            {
                errors.Add($"Point {i} has a negative radius ({p.R} mm); the profile must stay on one side of the axis.");
            }

            var q = Points[(i + 1) % Points.Count];
            if (Math.Abs(p.Z - q.Z) < MinLengthMm && Math.Abs(p.R - q.R) < MinLengthMm)
            {
                errors.Add($"Points {i} and {(i + 1) % Points.Count} are the same; the segment between them has no length.");
            }
        }

        if (errors.Count == 0 && Math.Abs(SignedArea()) < MinLengthMm * MinLengthMm)
        {
            errors.Add("The profile encloses no area.");
        }

        return errors;
    }

    /// <summary>Shoelace area of the profile in the (Z, R) plane, mm². Sign gives the winding.</summary>
    public double SignedArea()
    {
        double sum = 0;
        for (var i = 0; i < Points.Count; i++)
        {
            var p = Points[i];
            var q = Points[(i + 1) % Points.Count];
            sum += (p.Z * q.R) - (q.Z * p.R);
        }

        return sum / 2;
    }

    /// <summary>Volume of the revolved solid, mm³ (Pappus: 2π × ∫R dA over the profile).</summary>
    public double Volume()
    {
        double sum = 0;
        for (var i = 0; i < Points.Count; i++)
        {
            var p = Points[i];
            var q = Points[(i + 1) % Points.Count];
            sum += ((p.Z * q.R) - (q.Z * p.R)) * (p.R + q.R);
        }

        return Math.Abs(2 * Math.PI * sum / 6);
    }

    /// <summary>Bounding box of the revolved solid, mm.</summary>
    public Box3 Bounds()
    {
        var rMax = Points.Max(p => p.R);
        return new Box3(-rMax, -rMax, Points.Min(p => p.Z), rMax, rMax, Points.Max(p => p.Z));
    }
}
