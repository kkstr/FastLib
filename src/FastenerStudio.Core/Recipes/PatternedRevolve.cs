namespace FastenerStudio.Core.Recipes;

/// <summary>
/// The band of a bearing cage before its pockets are cut: between two planes across the part axis, from an
/// inner to an outer radius. The radii may lean (<see cref="Slope"/> mm per mm along the axis), as the cage
/// of a tapered roller bearing does.
/// </summary>
/// <param name="InnerR">Inner radius at Z = 0.</param>
/// <param name="OuterR">Outer radius at Z = 0.</param>
public sealed record CageBand(double ZLow, double ZHigh, double InnerR, double OuterR, double Slope = 0)
{
    /// <summary>Its section, in this order: inner low, inner high, outer high, outer low.</summary>
    public RevolveProfile Profile(string name, SeparateBody body) => new(name,
        [new(ZLow, InnerR + (Slope * ZLow)), new(ZHigh, InnerR + (Slope * ZHigh)),
            new(ZHigh, OuterR + (Slope * ZHigh)), new(ZLow, OuterR + (Slope * ZLow))],
        Body: body);
}

/// <summary>
/// A solid of revolution about its own axis, which lies in a plane through the part axis, repeated evenly
/// round the part axis: a bearing's balls or rollers, or the pockets of the cage that holds them.
/// </summary>
/// <param name="Name">Name of the pattern.</param>
/// <param name="Element">The first one, in its own coordinates: Z along its axis from its centre, R from that
/// axis. Its name, cut flag and body are the first one's feature.</param>
/// <param name="CentreZ">Where its centre is along the part axis.</param>
/// <param name="CentreR">How far its centre is from the part axis.</param>
/// <param name="TiltDegrees">Angle of its axis from the part axis, positive leaning outwards along +Z.</param>
/// <param name="Count">How many round the circle, the first included.</param>
/// <param name="CutsFrom">For a cut: the cage band it cuts the pockets in.</param>
public sealed record PatternedRevolve(
    string Name, RevolveProfile Element, double CentreZ, double CentreR, double TiltDegrees, int Count,
    CageBand? CutsFrom = null) : RecipeOperation(Name)
{
    private const int ArcSteps = 256;

    private double Sin => Math.Sin(TiltDegrees * Math.PI / 180);

    private double Cos => Math.Cos(TiltDegrees * Math.PI / 180);

    /// <summary>A point of the element (R negative for its other side) in the plane holding both axes.</summary>
    public ProfilePoint Meridian(ProfilePoint local) => new(
        CentreZ + (local.Z * Cos) - (local.R * Sin),
        CentreR + (local.Z * Sin) + (local.R * Cos));

    public override IReadOnlyList<string> Validate()
    {
        var errors = new List<string>(Element.Validate());
        if (Count < 2)
        {
            errors.Add("A pattern needs at least 2 instances.");
        }

        if (Element.IsCut != (CutsFrom is not null))
        {
            errors.Add("A cut needs the cage it cuts, and only a cut has one.");
        }

        if (!double.IsFinite(CentreZ) || !double.IsFinite(CentreR) || !double.IsFinite(TiltDegrees) || !(CentreR > 0))
        {
            errors.Add("The element is not placed off the part axis.");
        }

        return errors;
    }

    /// <summary>What all of them add to the part's volume, mm³ (negative for pockets).</summary>
    public double Volume() => CutsFrom is { } band ? -Count * InsideBand(band) : Count * Element.Volume();

    /// <summary>Bounding box of all of them, mm (bosses only).</summary>
    public Box3 Bounds(PartAxis axis)
    {
        var outline = Element.Outline(ArcSteps);
        Span<double> min = [double.MaxValue, double.MaxValue, double.MaxValue];
        Span<double> max = [double.MinValue, double.MinValue, double.MinValue];
        for (var k = 0; k < Count; k++)
        {
            var (s, c) = Math.SinCos(2 * Math.PI * k / Count);
            // Centre and axis as (along the part axis, radial 1, radial 2)
            double[] centre = [CentreZ, CentreR * c, CentreR * s];
            double[] direction = [Cos, Sin * c, Sin * s];
            for (var i = 0; i < 3; i++)
            {
                var across = Math.Sqrt(Math.Max(0, 1 - (direction[i] * direction[i])));
                foreach (var p in outline)
                {
                    var at = centre[i] + (p.Z * direction[i]);
                    min[i] = Math.Min(min[i], at - (p.R * across));
                    max[i] = Math.Max(max[i], at + (p.R * across));
                }
            }
        }

        return axis == PartAxis.Y
            ? new Box3(min[1], min[0], min[2], max[1], max[0], max[2])
            : new Box3(min[1], min[2], min[0], max[1], max[2], max[0]);
    }

    /// <summary>The volume of one element that lies inside the band, mm³: what its pocket removes.</summary>
    private double InsideBand(CageBand band)
    {
        const int Along = 200;
        const int Around = 240;
        var outline = Element.Outline(ArcSteps);
        var (first, last) = (outline.Min(p => p.Z), outline.Max(p => p.Z));
        // An element lying along the part axis leaves the band where its flat faces cut it: integrate up to
        // those places and on from them, not across them
        List<double> ends = [first, last];
        if (Math.Abs(Sin) < 1e-9)
        {
            ends.AddRange(new[] { (band.ZLow - CentreZ) / Cos, (band.ZHigh - CentreZ) / Cos }.Where(at => at > first && at < last));
            ends.Sort();
        }

        double total = 0;
        foreach (var (from, to) in ends.Zip(ends.Skip(1)))
        {
            var (middle, half) = ((from + to) / 2, (to - from) / 2);
            for (var i = 0; i < Along; i++)
            {
                // Closer steps at the ends, where a ball's radius changes fastest
                var theta = (i + 0.5) * Math.PI / Along;
                var s = middle - (half * Math.Cos(theta));
                var ds = half * Math.Sin(theta) * Math.PI / Along;
                var reach = ReachAt(outline, s);
                var axial = CentreZ + (s * Cos);
                var radial = CentreR + (s * Sin);
                double ring = 0;
                for (var j = 0; j < Around; j++)
                {
                    // Half way round is enough: the two sides of the plane through both axes mirror each other
                    var (sinPhi, cosPhi) = Math.SinCos((j + 0.5) * Math.PI / Around);
                    ring += RadialIntegral(band, reach, axial, radial, cosPhi, sinPhi);
                }

                total += ring * (2 * Math.PI / Around) * ds;
            }
        }

        return total;
    }

    /// <summary>∫ρ dρ along one ray from the element's axis, over the part of it that is inside the band.</summary>
    private double RadialIntegral(CageBand band, double reach, double axial, double radial, double cosPhi, double sinPhi)
    {
        var (from, to) = (0.0, reach);

        // Between the band's two faces: axial position falls by ρ cos φ sin τ
        var fall = cosPhi * Sin;
        if (Math.Abs(fall) < 1e-12)
        {
            if (axial < band.ZLow || axial > band.ZHigh)
            {
                return 0;
            }
        }
        else
        {
            var (a, b) = ((axial - band.ZLow) / fall, (axial - band.ZHigh) / fall);
            from = Math.Max(from, Math.Min(a, b));
            to = Math.Min(to, Math.Max(a, b));
        }

        if (from >= to)
        {
            return 0;
        }

        // Where the ray crosses the outer or inner radius: between those points it is all in or all out
        var x = cosPhi * Cos;
        var lean = band.Slope * fall;
        var qa = (x * x) + (sinPhi * sinPhi) - (lean * lean);
        Span<double> cuts = stackalloc double[6];
        cuts[0] = from;
        cuts[1] = to;
        var count = 2;
        foreach (var radiusAt0 in (ReadOnlySpan<double>)[band.InnerR, band.OuterR])
        {
            var k = radiusAt0 + (band.Slope * axial);
            var qb = (2 * radial * x) + (2 * k * lean);
            var qc = (radial * radial) - (k * k);
            var disc = (qb * qb) - (4 * qa * qc);
            if (disc <= 0 || Math.Abs(qa) < 1e-12)
            {
                continue;
            }

            var root = Math.Sqrt(disc);
            foreach (var at in (ReadOnlySpan<double>)[(-qb - root) / (2 * qa), (-qb + root) / (2 * qa)])
            {
                if (at > from && at < to)
                {
                    cuts[count++] = at;
                }
            }
        }

        cuts = cuts[..count];
        cuts.Sort();
        double sum = 0;
        for (var i = 1; i < cuts.Length; i++)
        {
            var mid = (cuts[i - 1] + cuts[i]) / 2;
            var z = axial - (mid * fall);
            var r2 = Math.Pow(radial + (mid * x), 2) + Math.Pow(mid * sinPhi, 2);
            var inner = band.InnerR + (band.Slope * z);
            var outer = band.OuterR + (band.Slope * z);
            if (r2 >= inner * inner && r2 <= outer * outer)
            {
                sum += ((cuts[i] * cuts[i]) - (cuts[i - 1] * cuts[i - 1])) / 2;
            }
        }

        return sum;
    }

    /// <summary>How far the element reaches from its own axis at s along it.</summary>
    private static double ReachAt(IReadOnlyList<ProfilePoint> outline, double s)
    {
        double reach = 0;
        for (var i = 0; i < outline.Count; i++)
        {
            var (p, q) = (outline[i], outline[(i + 1) % outline.Count]);
            if ((p.Z - s) * (q.Z - s) <= 0 && p.Z != q.Z)
            {
                reach = Math.Max(reach, p.R + ((q.R - p.R) * (s - p.Z) / (q.Z - p.Z)));
            }
        }

        return reach;
    }
}
