namespace FastenerStudio.Core.Recipes;

/// <summary>Makes the profile segment from point <see cref="Index"/> to the next one a circular arc
/// through <see cref="Mid"/> instead of a straight line.</summary>
public sealed record ProfileArc(int Index, ProfilePoint Mid);

/// <summary>Keeps a boss as its own solid body, with its own material (CAD library name) and colour
/// (0 to 1 each), e.g. the nylon insert of a lock nut.</summary>
public sealed record SeparateBody(string Material, double Red, double Green, double Blue);

/// <summary>
/// Closed profile in the (Z, R) half-plane revolved 360° about model Z.
/// The last point joins back to the first. Boss when <see cref="IsCut"/> is false.
/// Segments are straight except the one named by <see cref="Arc"/>.
/// </summary>
public sealed record RevolveProfile(string Name, IReadOnlyList<ProfilePoint> Points, bool IsCut = false, ProfileArc? Arc = null,
    SeparateBody? Body = null)
    : RecipeOperation(Name)
{
    private const double MinLengthMm = 1e-6;
    private const int ArcSteps = 2048; // fine enough that area and volume are good to about 1e-7

    /// <summary>The profile as a polygon, with the arc (if any) split into <paramref name="arcSteps"/> chords.</summary>
    public IReadOnlyList<ProfilePoint> Outline(int arcSteps)
    {
        if (Arc is null || Circle() is not { } circle)
        {
            return Points;
        }

        var from = Points[Arc.Index];
        var to = Points[(Arc.Index + 1) % Points.Count];
        double AngleOf(ProfilePoint p) => Math.Atan2(p.R - circle.R, p.Z - circle.Z);
        static double Turn(double a) => a < 0 ? a + (2 * Math.PI) : a;

        var start = AngleOf(from);
        var sweep = Turn(AngleOf(to) - start);
        if (Turn(AngleOf(Arc.Mid) - start) > sweep)
        {
            sweep -= 2 * Math.PI; // the arc goes the other way round
        }

        var points = Points.ToList();
        points.InsertRange(Arc.Index + 1, Enumerable.Range(1, arcSteps - 1).Select(i =>
        {
            var a = start + (sweep * i / arcSteps);
            return new ProfilePoint(circle.Z + (circle.Radius * Math.Cos(a)), circle.R + (circle.Radius * Math.Sin(a)));
        }));
        return points;
    }

    /// <summary>The circle through the arc's two ends and its mid point; null when they are in line.</summary>
    private (double Z, double R, double Radius)? Circle()
    {
        if (Arc is null || Arc.Index < 0 || Arc.Index >= Points.Count)
        {
            return null;
        }

        var a = Points[Arc.Index];
        var b = Arc.Mid;
        var c = Points[(Arc.Index + 1) % Points.Count];
        var d = 2 * ((a.Z * (b.R - c.R)) + (b.Z * (c.R - a.R)) + (c.Z * (a.R - b.R)));
        if (!double.IsFinite(d) || Math.Abs(d) < MinLengthMm * MinLengthMm)
        {
            return null;
        }

        static double Sq(ProfilePoint p) => (p.Z * p.Z) + (p.R * p.R);
        var z = ((Sq(a) * (b.R - c.R)) + (Sq(b) * (c.R - a.R)) + (Sq(c) * (a.R - b.R))) / d;
        var r = ((Sq(a) * (c.Z - b.Z)) + (Sq(b) * (a.Z - c.Z)) + (Sq(c) * (b.Z - a.Z))) / d;
        return (z, r, Math.Sqrt(Math.Pow(a.Z - z, 2) + Math.Pow(a.R - r, 2)));
    }

    public override IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (Points.Count < 3)
        {
            errors.Add("A revolve profile needs at least 3 points.");
            return errors;
        }

        if (IsCut && Body is not null)
        {
            errors.Add("Only a boss can make a separate body.");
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

        if (errors.Count == 0 && Arc is not null)
        {
            if (Circle() is null)
            {
                errors.Add("The arc needs a segment of this profile and a mid point off the line between its ends.");
            }
            else if (Outline(64).Any(p => p.R < -MinLengthMm))
            {
                errors.Add("The arc crosses the axis.");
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
        var points = Outline(ArcSteps);
        double sum = 0;
        for (var i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var q = points[(i + 1) % points.Count];
            sum += (p.Z * q.R) - (q.Z * p.R);
        }

        return sum / 2;
    }

    /// <summary>Volume of the revolved solid, mm³ (Pappus: 2π × ∫R dA over the profile).</summary>
    public double Volume()
    {
        var points = Outline(ArcSteps);
        double sum = 0;
        for (var i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var q = points[(i + 1) % points.Count];
            sum += ((p.Z * q.R) - (q.Z * p.R)) * (p.R + q.R);
        }

        return Math.Abs(2 * Math.PI * sum / 6);
    }

    /// <summary>Bounding box of the revolved solid, mm.</summary>
    public Box3 Bounds()
    {
        var points = Outline(ArcSteps);
        var rMax = points.Max(p => p.R);
        return new Box3(-rMax, -rMax, points.Min(p => p.Z), rMax, rMax, points.Max(p => p.Z));
    }
}
