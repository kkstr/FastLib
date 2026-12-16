using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Preview;

/// <summary>Indexed triangle mesh in mm, model axes.</summary>
/// <param name="Positions">x, y, z per vertex.</param>
/// <param name="Indices">Three vertex indices per triangle.</param>
/// <param name="Approximate">True when features were left out (cuts, threads): the CAD part has more detail.</param>
public sealed record PreviewMesh(float[] Positions, int[] Indices, bool Approximate)
{
    public int TriangleCount => Indices.Length / 3;
}

/// <summary>
/// Instant preview straight from a recipe, with no CAD system: revolved and extruded bosses are meshed;
/// cuts (chamfers) and threads are left out, so the preview is marked approximate. The exact shape comes
/// from the CAD adapter after a build.
/// </summary>
public static class RecipeMesher
{
    public const int Segments = 72;
    private const int ArcSteps = 12;

    public static PreviewMesh FromRecipe(PartRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        var positions = new List<float>();
        var indices = new List<int>();
        var approximate = false;
        foreach (var op in recipe.Operations)
        {
            switch (op)
            {
                case RevolveProfile { IsCut: false } revolve:
                    Lathe(revolve, positions, indices);
                    break;
                case ExtrudeProfile { IsCut: false } extrude:
                    Prism(extrude, positions, indices);
                    break;
                case MateReference:
                    break;
                default:
                    approximate = true;
                    break;
            }
        }

        if (recipe.Axis == PartAxis.Y)
        {
            // Built about Z above: turn (x, y, z) into (y, z, x). A rotation, so the triangles keep facing out.
            for (var i = 0; i < positions.Count; i += 3)
            {
                (positions[i], positions[i + 1], positions[i + 2]) = (positions[i + 1], positions[i + 2], positions[i]);
            }
        }

        return new PreviewMesh([.. positions], [.. indices], approximate);
    }

    /// <summary>Each profile edge becomes its own band (sharp profile corners, smooth around the axis).</summary>
    private static void Lathe(RevolveProfile op, List<float> positions, List<int> indices)
    {
        var points = op.Outline(ArcSteps);
        for (var i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var q = points[(i + 1) % points.Count];
            var start = positions.Count / 3;
            for (var j = 0; j <= Segments; j++)
            {
                var a = 2 * Math.PI * j / Segments;
                var (cos, sin) = (Math.Cos(a), Math.Sin(a));
                Add(positions, p.R * cos, p.R * sin, p.Z);
                Add(positions, q.R * cos, q.R * sin, q.Z);
            }

            for (var j = 0; j < Segments; j++)
            {
                var v = start + (2 * j);
                indices.AddRange([v, v + 1, v + 3, v, v + 3, v + 2]);
            }
        }
    }

    /// <summary>Flat-shaded prism: own vertices per side face, fan-triangulated caps (convex profiles);
    /// with a hole: annular caps (outline sampled along rays from the axis) and a bore wall.</summary>
    private static void Prism(ExtrudeProfile op, List<float> positions, List<int> indices)
    {
        if (op.HoleRadiusMm > 0)
        {
            PrismWithHole(op, positions, indices);
            return;
        }

        var n = op.Points.Count;
        for (var i = 0; i < n; i++)
        {
            var p = op.Points[i];
            var q = op.Points[(i + 1) % n];
            var v = positions.Count / 3;
            Add(positions, p.X, p.Y, op.ZStart);
            Add(positions, q.X, q.Y, op.ZStart);
            Add(positions, q.X, q.Y, op.ZEnd);
            Add(positions, p.X, p.Y, op.ZEnd);
            indices.AddRange([v, v + 1, v + 2, v, v + 2, v + 3]);
        }

        foreach (var z in new[] { op.ZStart, op.ZEnd })
        {
            var v = positions.Count / 3;
            foreach (var p in op.Points)
            {
                Add(positions, p.X, p.Y, z);
            }

            for (var i = 1; i < n - 1; i++)
            {
                indices.AddRange(z == op.ZEnd ? [v, v + i, v + i + 1] : [v, v + i + 1, v + i]);
            }
        }
    }

    private static void PrismWithHole(ExtrudeProfile op, List<float> positions, List<int> indices)
    {
        var n = op.Points.Count;
        for (var i = 0; i < n; i++)
        {
            var p = op.Points[i];
            var q = op.Points[(i + 1) % n];
            var v = positions.Count / 3;
            Add(positions, p.X, p.Y, op.ZStart);
            Add(positions, q.X, q.Y, op.ZStart);
            Add(positions, q.X, q.Y, op.ZEnd);
            Add(positions, p.X, p.Y, op.ZEnd);
            indices.AddRange([v, v + 1, v + 2, v, v + 2, v + 3]);
        }

        var r = op.HoleRadiusMm;
        foreach (var z in new[] { op.ZStart, op.ZEnd })
        {
            var v = positions.Count / 3;
            for (var j = 0; j <= Segments; j++)
            {
                var a = 2 * Math.PI * j / Segments;
                var (dx, dy) = (Math.Cos(a), Math.Sin(a));
                var rOut = RayToPolygon(op.Points, dx, dy);
                Add(positions, r * dx, r * dy, z);
                Add(positions, rOut * dx, rOut * dy, z);
            }

            for (var j = 0; j < Segments; j++)
            {
                var w = v + (2 * j);
                indices.AddRange([w, w + 1, w + 3, w, w + 3, w + 2]);
            }
        }

        var wall = positions.Count / 3;
        for (var j = 0; j <= Segments; j++)
        {
            var a = 2 * Math.PI * j / Segments;
            Add(positions, r * Math.Cos(a), r * Math.Sin(a), op.ZStart);
            Add(positions, r * Math.Cos(a), r * Math.Sin(a), op.ZEnd);
        }

        for (var j = 0; j < Segments; j++)
        {
            var w = wall + (2 * j);
            indices.AddRange([w, w + 1, w + 3, w, w + 3, w + 2]);
        }
    }

    /// <summary>Distance from the origin along (dx, dy) to the polygon outline (star-shaped about the origin).</summary>
    private static double RayToPolygon(IReadOnlyList<PlanePoint> points, double dx, double dy)
    {
        var best = double.MaxValue;
        for (var i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var q = points[(i + 1) % points.Count];
            var (ex, ey) = (q.X - p.X, q.Y - p.Y);
            var den = (dx * ey) - (dy * ex);
            if (Math.Abs(den) < 1e-12)
            {
                continue;
            }

            var t = ((p.X * ey) - (p.Y * ex)) / den;   // distance along the ray
            var u = ((p.X * dy) - (p.Y * dx)) / den;   // position along the edge
            if (t > 0 && u >= -1e-9 && u <= 1 + 1e-9)
            {
                best = Math.Min(best, t);
            }
        }

        return best;
    }

    private static void Add(List<float> positions, double x, double y, double z)
    {
        positions.Add((float)x);
        positions.Add((float)y);
        positions.Add((float)z);
    }
}
