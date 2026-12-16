namespace FastenerStudio.Core.Recipes;

/// <summary>The volume of one body and what it is made of (CAD library material name).</summary>
public sealed record BodyVolume(string? Material, double VolumeMm3);

/// <summary>
/// The volume of a recipe's solid without a CAD system, for the weight on a drawing. Bosses and cuts are
/// applied in order along the radius, then summed round and along the axis. A thread takes the cylinder
/// back to its pitch diameter, where the teeth and grooves of a real thread balance.
/// <para>Extrusions must be regular hexagons with a corner on +X (all the recipes have), so a twelfth of a
/// turn stands for the whole.</para>
/// </summary>
public static class RecipeVolume
{
    private const int TurnSteps = 24;      // across the 30 degrees
    private const int LengthSteps = 2000;  // along the part, shared out between the profile corners
    private const int ArcSteps = 48;
    private const double PitchDiameterFactor = 0.649519; // d - d2 = D - D2, per mm of pitch (ISO 68-1)
    private const double InternalMinorFactor = 1.082532;

    public static IReadOnlyList<BodyVolume> Measure(PartRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);

        var shapes = new List<Shape>();
        var separate = new List<BodyVolume>();
        var prisms = 0.0;
        foreach (var op in recipe.Operations)
        {
            switch (op)
            {
                case RevolveProfile { Body: { } body } revolve: // its own body, never cut afterwards
                    separate.Add(new BodyVolume(body.Material, revolve.Volume()));
                    break;
                case RevolveProfile revolve:
                    shapes.Add(Revolved(revolve));
                    break;
                case ExtrudeProfile extrude:
                    shapes.Add(Extruded(extrude));
                    break;
                case ThreadFeature thread:
                    shapes.Add(Threaded(thread));
                    break;
                case ExtrudeSketch sketch: // exact, and nothing else in a recipe cuts into it
                    prisms += sketch.Volume();
                    break;
            }
        }

        return [new BodyVolume(recipe.Material, Integrate(shapes) + prisms), .. separate];
    }

    /// <summary>A boss or cut: where it starts and stops along the axis, and the radii it covers there.</summary>
    private sealed record Shape(bool IsCut, IReadOnlyList<double> Corners, double Low, double High,
        Action<double, double, List<(double In, double Out)>> Radii);

    private static Shape Revolved(RevolveProfile revolve)
    {
        var points = revolve.Outline(ArcSteps);
        var crossings = new List<double>();
        return new Shape(revolve.IsCut, [.. points.Select(p => p.Z)], points.Min(p => p.Z), points.Max(p => p.Z), (z, _, spans) =>
        {
            crossings.Clear();
            for (var i = 0; i < points.Count; i++)
            {
                var (p, q) = (points[i], points[(i + 1) % points.Count]);
                if ((p.Z <= z && z < q.Z) || (q.Z <= z && z < p.Z))
                {
                    crossings.Add(p.R + ((z - p.Z) / (q.Z - p.Z) * (q.R - p.R)));
                }
            }

            crossings.Sort();
            for (var i = 0; i + 1 < crossings.Count; i += 2)
            {
                spans.Add((crossings[i], crossings[i + 1]));
            }
        });
    }

    private static Shape Extruded(ExtrudeProfile extrude)
    {
        if (!IsHexagonOnX(extrude.Points))
        {
            throw new NotSupportedException($"{extrude.Name}: only hexagonal extrusions can be measured.");
        }

        var apothem = extrude.InscribedRadius();
        var (low, high) = (Math.Min(extrude.ZStart, extrude.ZEnd), Math.Max(extrude.ZStart, extrude.ZEnd));
        return new Shape(extrude.IsCut, [low, high], low, high, (_, angle, spans) =>
        {
            // The angle is within 30 degrees of the corner on +X, so it always meets the same flat
            var edge = apothem / Math.Cos(angle - (Math.PI / 6));
            spans.Add((extrude.HoleRadiusMm, edge));
        });
    }

    private static Shape Threaded(ThreadFeature thread)
    {
        var d = thread.External ? thread.DiameterMm : thread.CosmeticDiameterMm; // major
        var pitchRadius = (d - (PitchDiameterFactor * thread.PitchMm)) / 2;
        var (inner, outer) = thread.External
            ? (pitchRadius, d / 2)
            : ((d - (InternalMinorFactor * thread.PitchMm)) / 2, pitchRadius);
        var (low, high) = (Math.Min(thread.StartZ, thread.EndZ), Math.Max(thread.StartZ, thread.EndZ));
        return new Shape(true, [low, high], low, high, (_, _, spans) => spans.Add((inner, outer)));
    }

    private static bool IsHexagonOnX(IReadOnlyList<PlanePoint> points)
    {
        if (points.Count != 6)
        {
            return false;
        }

        var radius = Math.Sqrt((points[0].X * points[0].X) + (points[0].Y * points[0].Y));
        return points.Select((p, i) => Math.Abs(p.X - (radius * Math.Cos(i * Math.PI / 3))) < 1e-6 &&
            Math.Abs(p.Y - (radius * Math.Sin(i * Math.PI / 3))) < 1e-6).All(ok => ok);
    }

    private static double Integrate(List<Shape> shapes)
    {
        var bosses = shapes.Where(s => !s.IsCut).ToList();
        if (bosses.Count == 0)
        {
            return 0;
        }

        var (from, to) = (bosses.Min(s => s.Low), bosses.Max(s => s.High));
        var corners = shapes.SelectMany(s => s.Corners).Where(z => z > from && z < to).Append(from).Append(to)
            .Order().ToList();
        var solid = new List<(double In, double Out)>();
        var spans = new List<(double In, double Out)>();
        var volume = 0.0;
        for (var segment = 0; segment + 1 < corners.Count; segment++)
        {
            var length = corners[segment + 1] - corners[segment];
            if (length < 1e-9)
            {
                continue;
            }

            var steps = Math.Max(4, (int)Math.Ceiling(length / (to - from) * LengthSteps));
            for (var i = 0; i < steps; i++)
            {
                var z = corners[segment] + ((i + 0.5) * length / steps);
                var area = 0.0;
                for (var turn = 0; turn < TurnSteps; turn++)
                {
                    var angle = (turn + 0.5) * Math.PI / 6 / TurnSteps;
                    solid.Clear();
                    foreach (var shape in shapes)
                    {
                        if (z < shape.Low || z > shape.High)
                        {
                            continue;
                        }

                        spans.Clear();
                        shape.Radii(z, angle, spans);
                        foreach (var span in spans)
                        {
                            if (shape.IsCut)
                            {
                                Remove(solid, span);
                            }
                            else
                            {
                                Add(solid, span);
                            }
                        }
                    }

                    foreach (var (inside, outside) in solid)
                    {
                        area += ((outside * outside) - (inside * inside)) / 2;
                    }
                }

                volume += area * (2 * Math.PI / TurnSteps) * (length / steps);
            }
        }

        return volume;
    }

    private static void Add(List<(double In, double Out)> solid, (double In, double Out) span)
    {
        if (span.Out <= span.In)
        {
            return;
        }

        for (var i = solid.Count - 1; i >= 0; i--)
        {
            if (solid[i].In <= span.Out && solid[i].Out >= span.In)
            {
                span = (Math.Min(span.In, solid[i].In), Math.Max(span.Out, solid[i].Out));
                solid.RemoveAt(i);
            }
        }

        solid.Add(span);
    }

    private static void Remove(List<(double In, double Out)> solid, (double In, double Out) span)
    {
        for (var i = solid.Count - 1; i >= 0; i--)
        {
            var (inside, outside) = solid[i];
            if (span.Out <= inside || span.In >= outside)
            {
                continue;
            }

            solid.RemoveAt(i);
            if (span.In > inside)
            {
                solid.Add((inside, span.In));
            }

            if (span.Out < outside)
            {
                solid.Add((span.Out, outside));
            }
        }
    }
}
