using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Fasteners;

/// <summary>
/// Socket head, countersunk and button head screws as a CAD-neutral recipe (axis and z = 0 as for
/// <see cref="HexHeadRecipe"/>). Build order: shank -> thread -> tip chamfer -> head -> socket ->
/// socket chamfer and head round (ISO 4762) -> mate reference.
/// Unlike the macro, each head is one revolved boss (no cylinder trimmed afterwards) and the socket is one
/// cut from the top (not a through hex filled back in); the finished solid is the same.
/// </summary>
public static class SocketScrewRecipe
{
    private const double Clear = 0.1; // how far cut profiles reach past the face they cut

    public static PartRecipe Build(FastenerEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (!evaluation.IsValid)
        {
            throw new ArgumentException("The fastener has problems: " + string.Join(" ", evaluation.Problems));
        }

        var spec = evaluation.Socket ?? throw new ArgumentException("Not a socket screw.", nameof(evaluation));
        var ops = HexHeadRecipe.Shank(spec);
        var k = spec.HeadHeight;
        var rk = spec.HeadDiameter / 2;

        switch (spec.Type.Family)
        {
            case FastenerFamily.Countersunk:
                ops.Add(new RevolveProfile("Countersunk Head", [new(0, 0), new(k, 0), new(k, rk), new(0, spec.D / 2)]));
                break;
            case FastenerFamily.ButtonHead:
                if (spec.HasCollar)
                {
                    var rc = spec.CollarDiameter / 2;
                    var c = spec.CollarThickness;
                    ops.Add(new RevolveProfile("Collar", [new(0, 0), new(c, 0), new(c, rc), new(0, rc)]));
                }

                ops.Add(ButtonHead(spec));
                break;
            default:
                ops.Add(new RevolveProfile("Head", [new(0, 0), new(k, 0), new(k, rk), new(0, rk)]));
                break;
        }

        ops.Add(new ExtrudeProfile("Socket", ExtrudeProfile.Hexagon(spec.SocketAcrossFlats), k - spec.SocketDepth, k, IsCut: true));
        if (spec.HasHeadFinish)
        {
            ops.Add(SocketChamfer(spec));
            ops.Add(HeadRound(spec));
        }

        ops.Add(spec.IsCountersunk
            ? new MateReference("Fastener", SeatingFaceZ: k, CylinderRadiusMm: spec.D / 2, MateAlignment.Any) // flush top
            : new MateReference("Fastener", SeatingFaceZ: 0, CylinderRadiusMm: spec.D / 2, MateAlignment.AntiAligned));

        return new PartRecipe(evaluation.Description, ops, evaluation.Properties, Expected(spec), spec.Material);
    }

    // ---------------------------------------------------------------- head shapes

    /// <summary>Spherical cap of the button head, from the rim (20% up the head) to the top centre.</summary>
    private static (double RimZ, double Radius, double CentreZ) Dome(SocketScrewSpec spec)
    {
        var rk = spec.HeadDiameter / 2;
        var rimZ = spec.CollarThickness + (0.2 * (spec.HeadHeight - spec.CollarThickness));
        var h = spec.HeadHeight - rimZ;
        var radius = ((rk * rk) + (h * h)) / (2 * h);
        return (rimZ, radius, spec.HeadHeight - radius);
    }

    private static RevolveProfile ButtonHead(SocketScrewSpec spec)
    {
        var rk = spec.HeadDiameter / 2;
        var (rimZ, radius, centreZ) = Dome(spec);
        var rimAngle = Math.Atan2(rk, rimZ - centreZ); // from the axis
        var mid = new ProfilePoint(centreZ + (radius * Math.Cos(rimAngle / 2)), radius * Math.Sin(rimAngle / 2));
        var zBase = spec.CollarThickness;
        return new RevolveProfile("Button Head",
            [new(zBase, 0), new(zBase, rk), new(rimZ, rk), new(spec.HeadHeight, 0)],
            Arc: new ProfileArc(2, mid));
    }

    /// <summary>120 degree countersink at the socket mouth, just past the hex corners.</summary>
    private static RevolveProfile SocketChamfer(SocketScrewSpec spec)
    {
        var k = spec.HeadHeight;
        var rTop = 0.7 * spec.SocketAcrossFlats;
        var rIn = 0.4 * spec.SocketAcrossFlats; // inside the socket, so in air
        var slope = 1 / Math.Tan(Math.PI / 3);  // axial per radial
        return new RevolveProfile("Socket Chamfer",
            [new(k + Clear, rTop + (Clear / slope)), new(k + Clear, rIn), new(k - ((rTop - rIn) * slope), rIn)],
            IsCut: true);
    }

    private static double RoundRadius(SocketScrewSpec spec) => 0.08 * spec.HeadDiameter;

    /// <summary>Rounded top edge of the cap head.</summary>
    private static RevolveProfile HeadRound(SocketScrewSpec spec)
    {
        var k = spec.HeadHeight;
        var edge = spec.HeadDiameter / 2;
        var rf = RoundRadius(spec);
        var zc = k - rf;       // arc centre
        var rc = edge - rf;
        var half = Math.Sqrt(0.5);
        return new RevolveProfile("Head Round",
            [new(k + Clear, rc), new(k + Clear, edge + (Clear / 2)), new(zc, edge + (Clear / 2)), new(zc, edge), new(k, rc)],
            IsCut: true,
            Arc: new ProfileArc(3, new(zc + (rf * half), rc + (rf * half))));
    }

    // ---------------------------------------------------------------- expected geometry

    /// <summary>Extents always; volume except with a modelled thread.</summary>
    public static ExpectedGeometry Expected(SocketScrewSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var rMax = Math.Max(spec.HeadDiameter, spec.CollarDiameter) / 2;
        var zMax = spec.HeadHeight;
        if (spec.Type.Family == FastenerFamily.ButtonHead)
        {
            // The socket takes away the crown: the highest point left is where the dome meets a flat of the hex.
            var (_, radius, centreZ) = Dome(spec);
            var apothem = spec.SocketAcrossFlats / 2;
            zMax = centreZ + Math.Sqrt((radius * radius) - (apothem * apothem));
        }

        var bounds = new Box3(-rMax, -rMax, -spec.ShankLength, rMax, rMax, zMax);
        double? volume = spec.ThreadMode == ThreadMode.Modelled ? null : HexHeadRecipe.ShankVolume(spec) + HeadVolume(spec);
        return new ExpectedGeometry(volume, bounds);
    }

    /// <summary>Everything above z = 0: head (and collar) less the socket and the head finish.</summary>
    private static double HeadVolume(SocketScrewSpec spec)
    {
        var k = spec.HeadHeight;
        var rk = spec.HeadDiameter / 2;
        var s = spec.SocketAcrossFlats;
        var hexArea = Math.Sqrt(3) / 2 * s * s;

        if (spec.Type.Family == FastenerFamily.ButtonHead)
        {
            var (rimZ, radius, centreZ) = Dome(spec);
            var rc = spec.CollarDiameter / 2;
            var c = spec.CollarThickness;
            var h = k - rimZ;
            var head = (Math.PI * rc * rc * c)
                + (Math.PI * rk * rk * (rimZ - c))
                + (Math.PI * h * ((3 * rk * rk) + (h * h)) / 6);
            // Socket under a domed top: integrate the dome height over the hexagon.
            var underDome = OverHexagon(s, edge => (Math.Pow(radius, 3) - Math.Pow((radius * radius) - (edge * edge), 1.5)) / 3);
            return head - (underDome + ((centreZ - (k - spec.SocketDepth)) * hexArea));
        }

        var body = spec.IsCountersunk
            ? Math.PI * k / 3 * ((rk * rk) + (rk * spec.D / 2) + (spec.D * spec.D / 4))
            : Math.PI * rk * rk * k;
        var v = body - (hexArea * spec.SocketDepth);
        if (spec.HasHeadFinish)
        {
            // Socket chamfer: the cone between the flats of the hex and its mouth radius.
            var rTop = 0.7 * s;
            double Moment(double r) => ((rTop * r * r / 2) - (r * r * r / 3)) / Math.Sqrt(3);
            v -= OverHexagon(s, edge => Moment(rTop) - Moment(edge));

            // Head round: square corner less quarter circle, taken round the axis (Pappus).
            var rf = RoundRadius(spec);
            var area = (1 - (Math.PI / 4)) * rf * rf;
            var centroid = rk - (rf * (10 - (3 * Math.PI)) / (3 * (4 - Math.PI)));
            v -= 2 * Math.PI * centroid * area;
        }

        return v;
    }

    /// <summary>
    /// Polar integral round a hexagon of across flats s: 12 equal wedges, where <paramref name="radial"/>
    /// gives the already-integrated radial part for a wedge ray that meets the hex edge at that radius.
    /// </summary>
    private static double OverHexagon(double s, Func<double, double> radial)
    {
        const int steps = 64; // Simpson's rule
        var width = Math.PI / 6 / steps;
        var sum = 0.0;
        for (var i = 0; i <= steps; i++)
        {
            var weight = i == 0 || i == steps ? 1 : i % 2 == 1 ? 4 : 2;
            sum += weight * radial(s / 2 / Math.Cos(i * width));
        }

        return 12 * sum * width / 3;
    }
}
