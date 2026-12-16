namespace FastenerStudio.Core.Recipes;

/// <summary>
/// Closed loops of lines and arcs in the model XY plane, extruded as one boss along Z from 0 to
/// <see cref="Depth"/>. The first loop is the outline; any further loops are holes through it (a circlip).
/// </summary>
public sealed record ExtrudeSketch(string Name, IReadOnlyList<SketchLoop> Loops, double Depth) : RecipeOperation(Name)
{
    public override IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (Loops.Count == 0 || Loops.Any(l => l.Construction || l.Curves.Count == 0))
        {
            errors.Add("Every loop needs curves, and none may be construction.");
            return errors;
        }

        if (!double.IsFinite(Depth) || Depth <= 0)
        {
            errors.Add("Extrude depth must be positive.");
        }

        foreach (var loop in Loops)
        {
            if (loop.Curves is [SketchCircleCurve])
            {
                continue;
            }

            if (loop.Curves.Any(c => c is SketchCircleCurve))
            {
                errors.Add("A circle must be a loop of its own.");
                continue;
            }

            for (var i = 0; i < loop.Curves.Count; i++)
            {
                var end = SketchGeometry.End(loop.Curves[i]);
                var next = SketchGeometry.Start(loop.Curves[(i + 1) % loop.Curves.Count]);
                if (Math.Abs(end.X - next.X) > 1e-6 || Math.Abs(end.Y - next.Y) > 1e-6)
                {
                    errors.Add($"The loop is open after curve {i}.");
                    break;
                }
            }
        }

        if (errors.Count == 0 && Area() <= 1e-9)
        {
            errors.Add("The outline encloses no area.");
        }

        return errors;
    }

    /// <summary>The outline less the holes, mm².</summary>
    public double Area() =>
        Math.Abs(SketchGeometry.SignedArea(Loops[0])) - Loops.Skip(1).Sum(l => Math.Abs(SketchGeometry.SignedArea(l)));

    public double Volume() => Area() * Depth;

    public Box3 Bounds()
    {
        var (minX, minY, maxX, maxY) = SketchGeometry.Bounds(Loops[0]);
        return new Box3(minX, minY, 0, maxX, maxY, Depth);
    }
}

/// <summary>Exact areas and extents of sketch curves (arcs included), for the expected geometry.</summary>
public static class SketchGeometry
{
    public static PlanePoint Start(SketchCurve curve) => curve switch
    {
        SketchLineCurve l => l.From,
        SketchArcCurve a => a.From,
        SketchCircleCurve c => new(c.Centre.X + c.Radius, c.Centre.Y),
        _ => throw new ArgumentException("Unknown curve.", nameof(curve)),
    };

    public static PlanePoint End(SketchCurve curve) => curve switch
    {
        SketchLineCurve l => l.To,
        SketchArcCurve a => a.To,
        SketchCircleCurve c => new(c.Centre.X + c.Radius, c.Centre.Y),
        _ => throw new ArgumentException("Unknown curve.", nameof(curve)),
    };

    /// <summary>Centre, radius, start angle and signed sweep (anticlockwise positive) of an arc.</summary>
    public static (PlanePoint Centre, double Radius, double Start, double Sweep) Arc(SketchArcCurve arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        var (a, b, c) = (arc.From, arc.Mid, arc.To);
        var d = 2 * ((a.X * (b.Y - c.Y)) + (b.X * (c.Y - a.Y)) + (c.X * (a.Y - b.Y)));
        static double Sq(PlanePoint p) => (p.X * p.X) + (p.Y * p.Y);
        var x = ((Sq(a) * (b.Y - c.Y)) + (Sq(b) * (c.Y - a.Y)) + (Sq(c) * (a.Y - b.Y))) / d;
        var y = ((Sq(a) * (c.X - b.X)) + (Sq(b) * (a.X - c.X)) + (Sq(c) * (b.X - a.X))) / d;
        var radius = Math.Sqrt(Math.Pow(a.X - x, 2) + Math.Pow(a.Y - y, 2));
        double AngleOf(PlanePoint p) => Math.Atan2(p.Y - y, p.X - x);
        static double Turn(double v) => v < 0 ? v + (2 * Math.PI) : v;
        var start = AngleOf(a);
        var sweep = Turn(AngleOf(c) - start);
        if (Turn(AngleOf(b) - start) > sweep)
        {
            sweep -= 2 * Math.PI; // clockwise
        }

        return (new PlanePoint(x, y), radius, start, sweep);
    }

    /// <summary>Area enclosed by a loop, positive when it runs anticlockwise (Green's theorem, exact for arcs).</summary>
    public static double SignedArea(SketchLoop loop)
    {
        ArgumentNullException.ThrowIfNull(loop);
        var sum = 0.0;
        foreach (var curve in loop.Curves)
        {
            switch (curve)
            {
                case SketchCircleCurve c:
                    sum += Math.PI * c.Radius * c.Radius;
                    break;
                case SketchLineCurve l:
                    sum += ((l.From.X * l.To.Y) - (l.To.X * l.From.Y)) / 2;
                    break;
                case SketchArcCurve a:
                    var (centre, r, _, sweep) = Arc(a);
                    sum += ((r * r * sweep) + (centre.X * (a.To.Y - a.From.Y)) - (centre.Y * (a.To.X - a.From.X))) / 2;
                    break;
            }
        }

        return sum;
    }

    /// <summary>Exact extents of a loop: the ends of each curve, and the quadrant points an arc passes.</summary>
    public static (double MinX, double MinY, double MaxX, double MaxY) Bounds(SketchLoop loop)
    {
        ArgumentNullException.ThrowIfNull(loop);
        var points = new List<PlanePoint>();
        foreach (var curve in loop.Curves)
        {
            switch (curve)
            {
                case SketchCircleCurve c:
                    points.Add(new(c.Centre.X - c.Radius, c.Centre.Y - c.Radius));
                    points.Add(new(c.Centre.X + c.Radius, c.Centre.Y + c.Radius));
                    break;
                case SketchLineCurve l:
                    points.Add(l.From);
                    points.Add(l.To);
                    break;
                case SketchArcCurve a:
                    points.Add(a.From);
                    points.Add(a.To);
                    var (centre, r, start, sweep) = Arc(a);
                    for (var k = -8; k <= 8; k++)
                    {
                        var quadrant = k * Math.PI / 2;
                        var along = sweep >= 0 ? quadrant - start : start - quadrant;
                        if (along > 0 && along < Math.Abs(sweep))
                        {
                            points.Add(new(centre.X + (r * Math.Cos(quadrant)), centre.Y + (r * Math.Sin(quadrant))));
                        }
                    }

                    break;
            }
        }

        return (points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
    }

    /// <summary>The loop as a polygon, each arc split into <paramref name="arcSteps"/> chords (for drawings).</summary>
    public static IReadOnlyList<PlanePoint> Outline(SketchLoop loop, int arcSteps = 64)
    {
        ArgumentNullException.ThrowIfNull(loop);
        var points = new List<PlanePoint>();
        foreach (var curve in loop.Curves)
        {
            switch (curve)
            {
                case SketchCircleCurve c:
                    points.AddRange(Enumerable.Range(0, arcSteps).Select(i =>
                        new PlanePoint(c.Centre.X + (c.Radius * Math.Cos(2 * Math.PI * i / arcSteps)), c.Centre.Y + (c.Radius * Math.Sin(2 * Math.PI * i / arcSteps)))));
                    break;
                case SketchLineCurve l:
                    points.Add(l.From);
                    break;
                case SketchArcCurve a:
                    var (centre, r, start, sweep) = Arc(a);
                    points.AddRange(Enumerable.Range(0, arcSteps).Select(i =>
                    {
                        var angle = start + (sweep * i / arcSteps);
                        return new PlanePoint(centre.X + (r * Math.Cos(angle)), centre.Y + (r * Math.Sin(angle)));
                    }));
                    break;
            }
        }

        return points;
    }
}
