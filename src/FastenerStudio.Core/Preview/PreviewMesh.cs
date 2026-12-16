using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Preview;

/// <summary>Indexed triangle mesh in mm, model axes (Z = part axis).</summary>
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

        return new PreviewMesh([.. positions], [.. indices], approximate);
    }

    /// <summary>Each profile edge becomes its own band (sharp profile corners, smooth around the axis).</summary>
    private static void Lathe(RevolveProfile op, List<float> positions, List<int> indices)
    {
        for (var i = 0; i < op.Points.Count; i++)
        {
            var p = op.Points[i];
            var q = op.Points[(i + 1) % op.Points.Count];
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

    /// <summary>Flat-shaded prism: own vertices per side face, fan-triangulated caps (convex profiles).</summary>
    private static void Prism(ExtrudeProfile op, List<float> positions, List<int> indices)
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

    private static void Add(List<float> positions, double x, double y, double z)
    {
        positions.Add((float)x);
        positions.Add((float)y);
        positions.Add((float)z);
    }
}
