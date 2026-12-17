using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Gears;

/// <summary>
/// The parts of the Gears tab, all about model Z, one face at z = 0. A round gear is a blank of revolution with
/// one tooth space cut through it and repeated: straight for a spur or ring gear, twisted for a helical gear,
/// a worm wheel or the thread of a worm. A rack is one extrusion, its teeth towards +Y and its pitch line on
/// the X axis.
/// </summary>
public static class GearRecipe
{
    private const double Past = 0.5; // how far a tooth space reaches past the blank, in modules
    private const int Slices = 2000; // along a worm wheel's width, for its volume and extents

    // SOLIDWORKS approximates a swept, twisted surface (seen: 0.1 % of a worm's volume, 0.01 mm on extents)
    private static ExpectedGeometry Twisted(double volume, Box3 bounds) =>
        new(volume, bounds, VolumeTolerance: 2e-3, LengthTolerance: 0.02);

    public static PartRecipe Build(GearEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (!evaluation.IsValid || evaluation.Type is null)
        {
            throw new ArgumentException("The gear is not valid: " + string.Join(" ", evaluation.Problems), nameof(evaluation));
        }

        return evaluation.Type.Kind switch
        {
            GearKind.Rack => Rack(evaluation),
            GearKind.Internal => Ring(evaluation),
            GearKind.Wheel => Wheel(evaluation),
            _ => Cylindrical(evaluation),
        };
    }

    private static PartRecipe Make(GearEvaluation e, IReadOnlyList<RecipeOperation> ops, ExpectedGeometry expected) =>
        new(e.Designation, ops, e.Properties, expected, e.Material) { FileStem = e.FileStem };

    private static IEnumerable<RecipeOperation> Mate(double bore) =>
        bore > 0 ? [new MateReference("Bore", 0, bore / 2, MateAlignment.AntiAligned)] : [];

    /// <summary>The blank of a spur, helical or worm: a disc with its bore, and a hub on the far face.</summary>
    private static RevolveProfile Disc(double tip, double width, double bore, double hub, double hubLength)
    {
        var inside = bore / 2;
        List<ProfilePoint> points = [new(0, inside), new(0, tip), new(width, tip)];
        if (hub > 0 && hubLength > 0)
        {
            points.AddRange([new(width, hub / 2), new(width + hubLength, hub / 2), new(width + hubLength, inside)]);
        }
        else
        {
            points.Add(new(width, inside));
        }

        return new RevolveProfile("Gear Blank", points);
    }

    /// <summary>Spur and helical gears, and the worm (a gear of one to four teeth, twisted several turns).</summary>
    private static PartRecipe Cylindrical(GearEvaluation e)
    {
        var (s, form) = (e.Sizes, e.Sizes.Form!);
        var m = e["module"];
        var worm = e.Type!.Kind == GearKind.Worm;
        var width = worm ? e["length"] : e["width"];
        var blank = Disc(s.TipRadius, width, e["bore"], e["hubDiameter"], e["hubLength"]);
        var cut = new ToothCut(worm ? "Thread" : "Teeth", form.Space(s.TipRadius + (Past * m)), width, form.Count, s.Twist * 180 / Math.PI);

        // Turning a section as it is swept leaves its area alone, so the volume is exact however it twists
        var volume = blank.Volume() - (form.Count * Math.Abs(SketchGeometry.SignedArea(form.Space(s.TipRadius))) * width);
        var reach = form.Reach(s.TipRadius, s.Twist);
        var (top, x0, x1, y0, y1) = (width, -reach.MinusX, reach.PlusX, -reach.MinusY, reach.PlusY);
        if (e["hubDiameter"] > 0 && e["hubLength"] > 0)
        {
            var hub = e["hubDiameter"] / 2;
            (top, x0, x1, y0, y1) = (width + e["hubLength"], Math.Min(x0, -hub), Math.Max(x1, hub), Math.Min(y0, -hub), Math.Max(y1, hub));
        }

        var box = new Box3(x0, y0, 0, x1, y1, top);
        return Make(e, [blank, cut, .. Mate(e["bore"])], s.Twist == 0 ? new ExpectedGeometry(volume, box) : Twisted(volume, box));
    }

    private static PartRecipe Ring(GearEvaluation e)
    {
        var (s, form, width, m) = (e.Sizes, e.Sizes.Form!, e["width"], e["module"]);
        var blank = new RevolveProfile("Gear Blank",
            [new(0, s.TipRadius), new(0, s.OutsideRadius), new(width, s.OutsideRadius), new(width, s.TipRadius)]);
        var cut = new ToothCut("Teeth", form.InternalSpace(s.TipRadius, s.TipRadius - (Past * m)), width, form.Count);
        var space = Math.Abs(SketchGeometry.SignedArea(form.InternalSpace(s.TipRadius, s.TipRadius)));
        var r = s.OutsideRadius;
        return Make(e, [blank, cut], new ExpectedGeometry(blank.Volume() - (form.Count * space * width), new Box3(-r, -r, 0, r, r, width)));
    }

    /// <summary>A worm wheel's radius at a place across its width: the throat wraps round the worm.</summary>
    public static double WheelRadius(GearSizes s, double width, double z)
    {
        ArgumentNullException.ThrowIfNull(s);
        var across = z - (width / 2);
        return Math.Abs(across) < s.ThroatRadius
            ? Math.Min(s.OutsideRadius, s.CentreDistance - Math.Sqrt((s.ThroatRadius * s.ThroatRadius) - (across * across)))
            : s.OutsideRadius;
    }

    private static RevolveProfile WheelBlank(GearEvaluation e)
    {
        var (s, width, inside) = (e.Sizes, e["width"], e["bore"] / 2);
        var (hub, hubLength) = (e["hubDiameter"] / 2, e["hubLength"]);
        var face = WheelRadius(s, width, 0);

        // Where the throat comes out to the rim, if it does before the faces
        var short_ = s.CentreDistance - s.OutsideRadius;
        var rim = Math.Sqrt(Math.Max(0, (s.ThroatRadius * s.ThroatRadius) - (short_ * short_)));
        var flat = rim < (width / 2) - 1e-6;

        List<ProfilePoint> points = [new(0, inside), new(0, face)];
        if (flat)
        {
            points.Add(new((width / 2) - rim, s.OutsideRadius));
        }

        var throat = points.Count - 1;
        if (flat)
        {
            points.Add(new((width / 2) + rim, s.OutsideRadius));
        }

        points.Add(new(width, face));
        if (hub > 0 && hubLength > 0)
        {
            points.AddRange([new(width, hub), new(width + hubLength, hub), new(width + hubLength, inside)]);
        }
        else
        {
            points.Add(new(width, inside));
        }

        return new RevolveProfile("Gear Blank", points, Arcs: [new ProfileArc(throat, new(width / 2, s.TipRadius))]);
    }

    private static PartRecipe Wheel(GearEvaluation e)
    {
        var (s, form, width, m) = (e.Sizes, e.Sizes.Form!, e["width"], e["module"]);
        var blank = WheelBlank(e);
        var cut = new ToothCut("Teeth", form.Space(s.OutsideRadius + (Past * m)), width, form.Count, s.Twist * 180 / Math.PI);

        // The space inside the rim, summed across the width (Simpson); then the tips, turning across it
        var step = width / Slices;
        var removed = 0.0;
        double x0 = 0, x1 = 0, y0 = 0, y1 = 0;
        for (var i = 0; i <= Slices; i++)
        {
            var radius = WheelRadius(s, width, step * i);
            var weight = i is 0 or Slices ? 1 : i % 2 == 1 ? 4 : 2;
            removed += weight * form.SpaceAreaWithin(radius);
        }

        const int Turns = 20000;
        for (var i = 0; i <= Turns; i++)
        {
            var z = width * i / Turns;
            var turned = s.Twist * z / width;
            var radius = WheelRadius(s, width, z);
            var reach = Reach(form, radius, turned);
            (x0, x1, y0, y1) = (Math.Max(x0, reach.MinusX), Math.Max(x1, reach.PlusX), Math.Max(y0, reach.MinusY), Math.Max(y1, reach.PlusY));
        }

        var hub = e["hubDiameter"] > 0 && e["hubLength"] > 0 ? e["hubDiameter"] / 2 : 0;
        var top = width + (hub > 0 ? e["hubLength"] : 0);
        var volume = blank.Volume() - (form.Count * removed * step / 3);
        return Make(e, [blank, cut, .. Mate(e["bore"])], Twisted(volume,
            new Box3(-Math.Max(x0, hub), -Math.Max(y0, hub), 0, Math.Max(x1, hub), Math.Max(y1, hub), top)));
    }

    /// <summary>How far the tooth tips reach along each axis with the gear turned by <paramref name="turned"/>.</summary>
    private static (double PlusX, double PlusY, double MinusX, double MinusY) Reach(ToothForm form, double tip, double turned)
    {
        var half = form.HalfAngle(tip);
        double Along(double direction)
        {
            var off = Math.Abs(Math.IEEERemainder(direction - turned, form.Pitch));
            return tip * Math.Cos(Math.Max(0, off - half));
        }

        return (Along(0), Along(Math.PI / 2), Along(Math.PI), Along(3 * Math.PI / 2));
    }

    /// <summary>A rack's outline, centred along X; also used by its drawing.</summary>
    public static SketchLoop RackOutline(GearEvaluation e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var (m, length, height) = (e["module"], e["length"], e["height"]);
        var slope = Math.Tan(e["pressureAngle"] * Math.PI / 180);
        var pitch = Math.PI * m;
        var count = (int)Math.Floor((length / pitch) + 1e-9);
        var (tipY, rootY, backY) = (m, -1.25 * m, m - height);
        var (atTip, atRoot) = ((pitch / 4) - (m * slope), (pitch / 4) + (1.25 * m * slope));
        var first = (-count * pitch / 2) + (pitch / 2);

        List<PlanePoint> points = [new(-length / 2, backY), new(length / 2, backY), new(length / 2, rootY)];
        for (var k = count - 1; k >= 0; k--)
        {
            var x = first + (k * pitch);
            points.AddRange([new(x + atRoot, rootY), new(x + atTip, tipY), new(x - atTip, tipY), new(x - atRoot, rootY)]);
        }

        points.Add(new(-length / 2, rootY));
        var curves = points.Select((p, i) => (SketchCurve)new SketchLineCurve(p, points[(i + 1) % points.Count]));
        return new SketchLoop([.. curves]);
    }

    private static PartRecipe Rack(GearEvaluation e)
    {
        var shape = new ExtrudeSketch("Rack", [RackOutline(e)], e["width"]);
        return Make(e, [shape], new ExpectedGeometry(shape.Volume(), shape.Bounds()));
    }
}
