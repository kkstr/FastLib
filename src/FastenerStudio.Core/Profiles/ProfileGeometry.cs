using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Profiles;

/// <summary>Section properties in mm, the centroid measured from the sketch origin and the second moments
/// about the centroid.</summary>
public sealed record SectionProperties(double Area, double CentroidX, double CentroidY, double Ix, double Iy, double Ixy);

/// <summary>
/// Corner arcs, curve lengths and section properties of a profile outline (port of the macro's LoopGeom,
/// LoopPoints and SectionProps).
/// </summary>
public static class ProfileGeometry
{
    /// <summary>Straight segments per corner arc when integrating section properties, as the macro does.</summary>
    private const int ArcSteps = 24;

    /// <summary>A line, or (Radius > 0) an arc from From to To around Centre.</summary>
    private readonly record struct Piece(PlanePoint From, PlanePoint To, PlanePoint Mid = default,
        PlanePoint Centre = default, double Radius = 0, double Start = 0, double Sweep = 0);

    /// <summary>The loop as sketch curves. Returns the problem when the corner radii don't fit.</summary>
    public static string? TryCurves(OutlineLoop loop, out IReadOnlyList<SketchCurve> curves)
    {
        ArgumentNullException.ThrowIfNull(loop);
        if (loop.Corners is null)
        {
            curves = [new SketchCircleCurve(new(loop.CentreX, loop.CentreY), loop.Radius)];
            return null;
        }

        var problem = TryPieces(loop.Corners, out var pieces);
        curves = [.. pieces.Select(p => p.Radius > 0
            ? (SketchCurve)new SketchArcCurve(p.From, p.To, p.Mid)
            : new SketchLineCurve(p.From, p.To))];
        return problem;
    }

    private static string? TryPieces(IReadOnlyList<Corner> c, out List<Piece> pieces)
    {
        pieces = [];
        var n = c.Count;
        var a = new PlanePoint[n];
        var b = new PlanePoint[n];
        var arcs = new Piece?[n];
        var dist = new double[n];
        for (var i = 0; i < n; i++)
        {
            Corner prev = c[(i + n - 1) % n], here = c[i], next = c[(i + 1) % n];
            double ux = here.X - prev.X, uy = here.Y - prev.Y, lu = Math.Sqrt((ux * ux) + (uy * uy));
            double vx = next.X - here.X, vy = next.Y - here.Y, lv = Math.Sqrt((vx * vx) + (vy * vy));
            if (lu < 0.000001 || lv < 0.000001)
            {
                return "Two corners of the outline coincide - check the dimensions.";
            }

            ux /= lu;
            uy /= lu;
            vx /= lv;
            vy /= lv;
            a[i] = b[i] = new(here.X, here.Y);
            if (here.R <= 0)
            {
                continue;
            }

            var cosT = -((ux * vx) + (uy * vy)); // angle between the two edges
            if (cosT is > 0.9999 or < -0.9999)
            {
                return "An outline edge folds back on itself - check the dimensions.";
            }

            dist[i] = here.R / Math.Sqrt((1 - cosT) / (1 + cosT)); // r / tan(half angle)
            a[i] = new(here.X - (ux * dist[i]), here.Y - (uy * dist[i]));
            b[i] = new(here.X + (vx * dist[i]), here.Y + (vy * dist[i]));
            double sx = -ux + vx, sy = -uy + vy, ls = Math.Sqrt((sx * sx) + (sy * sy));
            sx /= ls; // bisector
            sy /= ls;
            var hc = here.R / Math.Sqrt((1 - cosT) / 2); // corner to centre = r / sin(half angle)
            var o = new PlanePoint(here.X + (sx * hc), here.Y + (sy * hc));
            var mid = new PlanePoint(here.X + (sx * (hc - here.R)), here.Y + (sy * (hc - here.R)));
            var start = Math.Atan2(a[i].Y - o.Y, a[i].X - o.X);
            var sweep = Math.IEEERemainder(Math.Atan2(b[i].Y - o.Y, b[i].X - o.X) - start, 2 * Math.PI);
            arcs[i] = new Piece(a[i], b[i], mid, o, here.R, start, sweep);
        }

        for (var i = 0; i < n; i++)
        {
            var j = (i + 1) % n;
            var edge = Math.Sqrt(Math.Pow(c[j].X - c[i].X, 2) + Math.Pow(c[j].Y - c[i].Y, 2));
            if (dist[i] + dist[j] > edge + 0.00001)
            {
                return "A corner radius is too big for the edge it sits on - reduce it.";
            }
        }

        for (var i = 0; i < n; i++)
        {
            var j = (i + 1) % n;
            if (arcs[i] is { } arc)
            {
                pieces.Add(arc);
            }

            if (Distance(b[i], a[j]) > 0.000001)
            {
                pieces.Add(new Piece(b[i], a[j]));
            }
        }

        return null;
    }

    /// <summary>The loop as a polyline, corner arcs sampled (the last point joins back to the first).</summary>
    public static IReadOnlyList<PlanePoint> Sample(OutlineLoop loop, int circleSteps = 96)
    {
        ArgumentNullException.ThrowIfNull(loop);
        if (loop.Corners is null)
        {
            return [.. Enumerable.Range(0, circleSteps).Select(i => new PlanePoint(
                loop.CentreX + (loop.Radius * Math.Cos(2 * Math.PI * i / circleSteps)),
                loop.CentreY + (loop.Radius * Math.Sin(2 * Math.PI * i / circleSteps))))];
        }

        var points = new List<PlanePoint>();
        TryPieces(loop.Corners, out var pieces);
        foreach (var p in pieces)
        {
            if (p.Radius > 0)
            {
                points.AddRange(Enumerable.Range(0, ArcSteps + 1).Select(j => new PlanePoint(
                    p.Centre.X + (p.Radius * Math.Cos(p.Start + (p.Sweep * j / ArcSteps))),
                    p.Centre.Y + (p.Radius * Math.Sin(p.Start + (p.Sweep * j / ArcSteps))))));
            }
            else
            {
                points.Add(p.From);
            }
        }

        return points;
    }

    /// <summary>Exact length of a loop.</summary>
    public static double Length(OutlineLoop loop)
    {
        ArgumentNullException.ThrowIfNull(loop);
        if (loop.Corners is null)
        {
            return 2 * Math.PI * loop.Radius;
        }

        TryPieces(loop.Corners, out var pieces);
        return pieces.Sum(p => p.Radius > 0 ? p.Radius * Math.Abs(p.Sweep) : Distance(p.From, p.To));
    }

    /// <summary>Exact material area: the first solid loop less the others.</summary>
    public static double ExactArea(IEnumerable<OutlineLoop> loops)
    {
        ArgumentNullException.ThrowIfNull(loops);
        double total = 0;
        var first = true;
        foreach (var loop in loops.Where(l => !l.Construction))
        {
            double area;
            if (loop.Corners is null)
            {
                area = Math.PI * loop.Radius * loop.Radius;
            }
            else
            {
                TryPieces(loop.Corners, out var pieces);

                // Chord polygon plus the circular segment outside (or inside) each chord
                area = Math.Abs(pieces.Sum(p =>
                    (((p.From.X * p.To.Y) - (p.To.X * p.From.Y)) / 2) +
                    (p.Radius * p.Radius * (p.Sweep - Math.Sin(p.Sweep)) / 2)));
            }

            total += first ? area : -area;
            first = false;
        }

        return total;
    }

    /// <summary>Section properties as the macro computes them. Pass loops without insulation.</summary>
    public static SectionProperties Section(IEnumerable<OutlineLoop> loops)
    {
        ArgumentNullException.ThrowIfNull(loops);
        double area = 0, sxt = 0, syt = 0, ixxt = 0, iyyt = 0, ixyt = 0;
        var sign = 1;
        foreach (var loop in loops.Where(l => !l.Construction))
        {
            double a = 0, sx = 0, sy = 0, ixx = 0, iyy = 0, ixy = 0;
            if (loop.Corners is null)
            {
                double r = loop.Radius, x = loop.CentreX, y = loop.CentreY;
                a = Math.PI * r * r;
                sx = a * y;
                sy = a * x;
                ixx = (Math.PI * Math.Pow(r, 4) / 4) + (a * y * y);
                iyy = (Math.PI * Math.Pow(r, 4) / 4) + (a * x * x);
                ixy = a * x * y;
            }
            else
            {
                var p = Sample(loop);
                for (var i = 0; i < p.Count; i++)
                {
                    var (x0, y0) = (p[i].X, p[i].Y);
                    var (x1, y1) = (p[(i + 1) % p.Count].X, p[(i + 1) % p.Count].Y);
                    var cr = (x0 * y1) - (x1 * y0);
                    a += cr / 2;
                    sx += (y0 + y1) * cr / 6;
                    sy += (x0 + x1) * cr / 6;
                    ixx += ((y0 * y0) + (y0 * y1) + (y1 * y1)) * cr / 12;
                    iyy += ((x0 * x0) + (x0 * x1) + (x1 * x1)) * cr / 12;
                    ixy += ((x0 * y1) + (2 * x0 * y0) + (2 * x1 * y1) + (x1 * y0)) * cr / 24;
                }

                if (a < 0)
                {
                    (a, sx, sy, ixx, iyy, ixy) = (-a, -sx, -sy, -ixx, -iyy, -ixy);
                }
            }

            area += sign * a;
            sxt += sign * sx;
            syt += sign * sy;
            ixxt += sign * ixx;
            iyyt += sign * iyy;
            ixyt += sign * ixy;
            sign = -1;
        }

        if (area <= 0)
        {
            return new(area, 0, 0, 0, 0, 0);
        }

        double xc = syt / area, yc = sxt / area;
        return new(area, xc, yc, ixxt - (area * yc * yc), iyyt - (area * xc * xc), ixyt - (area * xc * yc));
    }

    private static double Distance(PlanePoint a, PlanePoint b) =>
        Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));
}
