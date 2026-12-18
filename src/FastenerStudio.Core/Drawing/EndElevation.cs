using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Drawing;

/// <summary>
/// A bearing seen along its axis, from the -Z end of its section, with what is behind something left out: the
/// edges of rings, seals and the cage, and the balls or rollers where they show between them.
/// </summary>
internal static class EndElevation
{
    private const double Near = 0.01; // mm: closer than this in depth or radius counts as the same
    private const int Around = 720;   // samples round a ring edge
    private const double FaceSlack = 0.05; // a face that leans rises this much at most across Near

    /// <summary>A ring, seal or cage: its section, the radii it covers and the corners of the section.</summary>
    private sealed record Solid(
        bool Cage, IReadOnlyList<ProfilePoint> Outline, IReadOnlyList<ProfilePoint> Corners, double Inner, double Outer)
    {
        /// <summary>How far along the axis its face is at a radius; null where it isn't.</summary>
        public double? Front(double radius)
        {
            double? front = null;
            for (var i = 0; i < Outline.Count; i++)
            {
                var (p, q) = (Outline[i], Outline[(i + 1) % Outline.Count]);
                if ((p.R <= radius && radius < q.R) || (q.R <= radius && radius < p.R))
                {
                    var z = p.Z + ((radius - p.R) / (q.R - p.R) * (q.Z - p.Z));
                    front = front is { } f ? Math.Min(f, z) : z;
                }
            }

            return front;
        }
    }

    /// <summary>One ball or roller: its silhouette (convex) with how far along the axis each point of it is, the
    /// rim of its near end when it leans, its nearest point and its middle.</summary>
    private sealed record Element(
        IReadOnlyList<(double U, double V, double Z)> Silhouette, IReadOnlyList<(double U, double V, double Z)> Rim,
        double Front, double Middle)
    {
        // Its bounding box, so most places are ruled out without walking the outline
        private readonly double _minU = Silhouette.Min(p => p.U) - Near;
        private readonly double _maxU = Silhouette.Max(p => p.U) + Near;
        private readonly double _minV = Silhouette.Min(p => p.V) - Near;
        private readonly double _maxV = Silhouette.Max(p => p.V) + Near;

        public bool Covers(double u, double v)
        {
            if (u < _minU || u > _maxU || v < _minV || v > _maxV)
            {
                return false;
            }

            for (var i = 0; i < Silhouette.Count; i++)
            {
                var (a, b) = (Silhouette[i], Silhouette[(i + 1) % Silhouette.Count]);
                var (du, dv) = (b.U - a.U, b.V - a.V);
                var length = Math.Sqrt((du * du) + (dv * dv));
                if ((du * (v - a.V)) - (dv * (u - a.U)) < Near * length)
                {
                    return false;
                }
            }

            return true;
        }
    }

    public static void Draw(View view, IReadOnlyList<RevolveProfile> bodies, IReadOnlyList<PatternedRevolve> elements)
    {
        ArgumentNullException.ThrowIfNull(bodies);
        ArgumentNullException.ThrowIfNull(elements);
        var solids = bodies.Select(b =>
        {
            var outline = b.Outline(10);
            return new Solid(b.Name.Contains("Cage", StringComparison.Ordinal), outline, Corners(b),
                outline.Min(p => p.R), outline.Max(p => p.R));
        }).ToList();
        var rolling = elements.SelectMany(Instances).ToList();

        // Is another solid nearer than this depth at this place?
        bool Hidden(double u, double v, double depth, Solid own)
        {
            var radius = Math.Sqrt((u * u) + (v * v));
            foreach (var s in solids)
            {
                if (s != own && radius > s.Inner + Near && radius < s.Outer - Near && s.Front(radius) < depth - Near)
                {
                    return true;
                }
            }

            return false;
        }

        // A corner of a section is an edge to be seen when nothing of its own solid stands before it, on one
        // side of it or the other. Each radius is drawn once, where any solid with such a corner shows it
        static bool OwnFace(Solid s, ProfilePoint p) =>
            p.Z <= Math.Max(s.Front(p.R - Near) ?? double.MaxValue, s.Front(p.R + Near) ?? double.MaxValue) + FaceSlack;
        var edges = solids
            .SelectMany(s => s.Corners.Where(p => p.R > Near && OwnFace(s, p)).Select(p => (Solid: s, At: p)))
            .GroupBy(e => Math.Round(e.At.R, 2))
            .OrderBy(g => g.Key);
        foreach (var edge in edges)
        {
            var radius = edge.First().At.R;
            (double U, double V) At(double t) => (radius * Math.Cos(2 * Math.PI * t), radius * Math.Sin(2 * Math.PI * t));
            Stroke(view, At, Around, p => edge.Any(e => !Hidden(p.U, p.V, e.At.Z, e.Solid)
                && !rolling.Any(r => r.Front < e.At.Z - Near && r.Covers(p.U, p.V))));
        }

        foreach (var element in rolling)
        {
            foreach (var outline in new[] { element.Silhouette, element.Rim })
            {
                if (outline.Count > 0)
                {
                    Trace(view, element, outline, solids, rolling);
                }
            }
        }
    }

    /// <summary>An outline of one ball or roller, where it can be seen. A ring hides what is behind its face; a
    /// cage only where its face is in front of the whole element, for one that passes through it has its pocket
    /// open there.</summary>
    private static void Trace(View view, Element element, IReadOnlyList<(double U, double V, double Z)> outline,
        List<Solid> solids, List<Element> rolling)
    {
        (double U, double V, double Z) Point(double t)
        {
            var along = t * outline.Count;
            var i = (int)along % outline.Count;
            var (a, b) = (outline[i], outline[(i + 1) % outline.Count]);
            var f = along - Math.Floor(along);
            return (a.U + ((b.U - a.U) * f), a.V + ((b.V - a.V) * f), a.Z + ((b.Z - a.Z) * f));
        }

        // Depth goes with the place along the outline, so the curve asked about is looked up again by it
        var depths = new Dictionary<(double, double), double>();
        (double U, double V) At(double t)
        {
            var p = Point(t);
            depths[(p.U, p.V)] = p.Z;
            return (p.U, p.V);
        }

        bool Seen((double U, double V) p)
        {
            var radius = Math.Sqrt((p.U * p.U) + (p.V * p.V));
            var depth = depths[p];
            foreach (var s in solids)
            {
                // Edges included, or a sliver shows where two solids meet at one radius
                if (radius > s.Inner - Near && radius < s.Outer + Near
                    && s.Front(Math.Clamp(radius, s.Inner + Near, s.Outer - Near)) < (s.Cage ? element.Front : depth) - Near)
                {
                    return false;
                }
            }

            return !rolling.Any(o => o != element && o.Middle < element.Middle - Near && o.Covers(p.U, p.V));
        }

        Stroke(view, At, outline.Count * 8, Seen);
    }

    /// <summary>The points of a section where its edge changes direction, as a circle seen on the part.</summary>
    private static List<ProfilePoint> Corners(RevolveProfile body)
    {
        var points = body.Points;
        return [.. points.Where((p, i) =>
        {
            var (before, after) = ((i + points.Count - 1) % points.Count, (i + 1) % points.Count);
            if (body.Arcs?.Any(a => a.Index == i || a.Index == before) == true)
            {
                return true;
            }

            var (a, b) = (points[before], points[after]);
            return Math.Abs(((p.Z - a.Z) * (b.R - a.R)) - ((p.R - a.R) * (b.Z - a.Z))) > 1e-9;
        })];
    }

    /// <summary>Each element of a set where it stands round the axis.</summary>
    private static IEnumerable<Element> Instances(PatternedRevolve set)
    {
        const int Turns = 96;
        var (sin, cos) = Math.SinCos(set.TiltDegrees * Math.PI / 180);

        // A point of the one on +U: radial and sideways as seen along the part axis, and its place along it
        (double U, double V, double Z) Surface(ProfilePoint p, int i)
        {
            var (s, c) = Math.SinCos(2 * Math.PI * i / Turns);
            return (set.CentreR + (p.Z * sin) + (p.R * c * cos), p.R * s, set.CentreZ + (p.Z * cos) - (p.R * c * sin));
        }

        var points = set.Element.Outline(16).SelectMany(p => Enumerable.Range(0, Turns).Select(i => Surface(p, i))).ToList();
        var hull = Hull(points);

        // A leaning roller shows the rim of its near end inside its outline
        var rim = new List<(double U, double V, double Z)>();
        var ends = set.Element.Points.Where(p => p.R > 0).ToList();
        if (set.TiltDegrees != 0 && set.Element.Arcs is null && ends.Count == 2)
        {
            var near = ends.MinBy(p => p.Z * cos);
            rim.AddRange(Enumerable.Range(0, Turns).Select(i => Surface(near, i)));
        }

        var front = points.Min(p => p.Z);
        for (var k = 0; k < set.Count; k++)
        {
            var (s, c) = Math.SinCos(2 * Math.PI * k / set.Count);
            (double, double, double) Turned((double U, double V, double Z) p) => ((p.U * c) - (p.V * s), (p.U * s) + (p.V * c), p.Z);
            yield return new Element([.. hull.Select(Turned)], [.. rim.Select(Turned)], front, set.CentreZ);
        }
    }

    /// <summary>The convex hull, anticlockwise (Andrew's monotone chain). Of points that fall on one another
    /// the nearest along the axis is kept.</summary>
    private static List<(double U, double V, double Z)> Hull(List<(double U, double V, double Z)> points)
    {
        var sorted = points.GroupBy(p => (Math.Round(p.U, 6), Math.Round(p.V, 6)))
            .Select(g => g.MinBy(p => p.Z))
            .OrderBy(p => p.U).ThenBy(p => p.V).ToList();
        static double Cross((double U, double V, double Z) o, (double U, double V, double Z) a, (double U, double V, double Z) b) =>
            ((a.U - o.U) * (b.V - o.V)) - ((a.V - o.V) * (b.U - o.U));
        List<(double U, double V, double Z)> Half(IEnumerable<(double U, double V, double Z)> run)
        {
            var half = new List<(double U, double V, double Z)>();
            foreach (var p in run)
            {
                while (half.Count > 1 && Cross(half[^2], half[^1], p) <= 1e-9)
                {
                    half.RemoveAt(half.Count - 1);
                }

                half.Add(p);
            }

            half.RemoveAt(half.Count - 1);
            return half;
        }

        return [.. Half(sorted), .. Half(Enumerable.Reverse(sorted))];
    }

    /// <summary>The parts of a closed curve (t from 0 to 1) that can be seen.</summary>
    private static void Stroke(View view, Func<double, (double U, double V)> at, int samples, Func<(double U, double V), bool> seen)
    {
        var visible = Enumerable.Range(0, samples).Select(i => seen(at((double)i / samples))).ToArray();
        if (visible.All(v => v))
        {
            view.Poly(LineStyle.Visible, true, [.. Enumerable.Range(0, samples).Select(i => at((double)i / samples))]);
            return;
        }

        // Where it goes in or out of sight, found closely enough that lines end on the edge that hides them
        double Change(double from, double to)
        {
            var was = seen(at(from % 1));
            for (var i = 0; i < 12; i++)
            {
                var mid = (from + to) / 2;
                (from, to) = seen(at(mid % 1)) == was ? (mid, to) : (from, mid);
            }

            return (from + to) / 2;
        }

        // Each run of visible samples, starting from one out of sight so that no run is cut in two
        var start = Array.IndexOf(visible, false);
        var run = new List<(double U, double V)>();
        for (var i = 0; i < samples; i++)
        {
            var (here, next) = ((start + i) % samples, (start + i + 1) % samples);
            var (t, after) = ((double)(start + i) / samples, (double)(start + i + 1) / samples);
            if (visible[here])
            {
                run.Add(at(t % 1));
            }

            if (visible[here] != visible[next])
            {
                var edge = at(Change(t, after) % 1);
                run.Add(edge);
                if (visible[here])
                {
                    view.Poly(LineStyle.Visible, false, [.. run]);
                    run.Clear();
                }
            }
        }
    }
}
