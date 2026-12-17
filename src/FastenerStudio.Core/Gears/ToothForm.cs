using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Gears;

/// <summary>
/// The teeth round one axis: how many, where their flanks start and end, and the half angle a tooth covers at
/// each radius. Tooth 0 is centred on +X. The space between two teeth is what gets cut.
/// <para>A flank is one arc through three points of its true curve, so it is representative rather than exact.</para>
/// </summary>
/// <param name="Count">Teeth, or the starts of a worm.</param>
/// <param name="Root">Radius of the bottom of the spaces.</param>
/// <param name="FlankFrom">Where the curved flank starts; below it, down to the root, the flank is radial.</param>
/// <param name="Tip">Outer radius of the teeth.</param>
/// <param name="HalfAngle">Half the angle of a tooth at a radius, radians.</param>
public sealed record ToothForm(int Count, double Root, double FlankFrom, double Tip, Func<double, double> HalfAngle)
{
    public double Pitch => 2 * Math.PI / Count;

    /// <summary>Teeth of an involute gear (ISO 53 proportions when the radii are the usual ones).</summary>
    public static ToothForm Involute(int teeth, double pitchRadius, double pressureAngle, double root, double tip)
    {
        var baseRadius = pitchRadius * Math.Cos(pressureAngle);
        var from = Math.Max(root, baseRadius);
        if (from - root < 0.02 * (tip - root))
        {
            from = root; // too short a straight piece to draw
        }

        return new ToothForm(teeth, root, from, tip,
            r => (Math.PI / (2 * teeth)) + Inv(pressureAngle) - Inv(Math.Acos(Math.Min(1, baseRadius / r))));
    }

    /// <summary>The thread of a worm seen across its axis: a straight flank along the axis (ZA form) becomes a
    /// spiral there. The thread and the space are each half the axial pitch on the pitch circle.</summary>
    public static ToothForm Worm(int starts, double module, double pitchRadius, double pressureAngle, double root, double tip) =>
        new(starts, root, root, tip,
            r => Math.PI / starts * (0.5 - (2 * (r - pitchRadius) * Math.Tan(pressureAngle) / (Math.PI * module))));

    private static double Inv(double angle) => Math.Tan(angle) - angle;

    /// <summary>The space between teeth 0 and 1, from the root out to <paramref name="outer"/>; past the tip it
    /// runs straight out, so that a cut leaves no slivers.</summary>
    public SketchLoop Space(double outer)
    {
        var (a, b) = (HalfAngle(Tip), HalfAngle(FlankFrom));
        var middle = (FlankFrom + Tip) / 2;
        var mid = HalfAngle(middle);
        var past = outer - Tip > 1e-6;
        var straight = FlankFrom - Root > 1e-6;
        List<SketchCurve> curves = [];
        if (past)
        {
            curves.Add(new SketchLineCurve(At(outer, a), At(Tip, a)));
        }

        curves.Add(new SketchArcCurve(At(Tip, a), At(FlankFrom, b), At(middle, mid)));
        if (straight)
        {
            curves.Add(new SketchLineCurve(At(FlankFrom, b), At(Root, b)));
        }

        curves.Add(new SketchArcCurve(At(Root, b), At(Root, Pitch - b), At(Root, Pitch / 2)));
        if (straight)
        {
            curves.Add(new SketchLineCurve(At(Root, Pitch - b), At(FlankFrom, Pitch - b)));
        }

        curves.Add(new SketchArcCurve(At(FlankFrom, Pitch - b), At(Tip, Pitch - a), At(middle, Pitch - mid)));
        if (past)
        {
            curves.Add(new SketchLineCurve(At(Tip, Pitch - a), At(outer, Pitch - a)));
        }

        var end = past ? outer : Tip;
        curves.Add(new SketchArcCurve(At(end, Pitch - a), At(end, a), At(end, Pitch / 2)));
        return new SketchLoop(curves);
    }

    /// <summary>
    /// The space of an internal gear, centred on +X: this form's own "tooth" shape (flanks out to
    /// <see cref="Tip"/>, the roots of the ring) reaching from <paramref name="from"/>, inside the ring's bore.
    /// </summary>
    /// <param name="inner">The tip radius of the ring's teeth.</param>
    public SketchLoop InternalSpace(double inner, double from)
    {
        var start = Math.Max(inner, FlankFrom);
        var (a, b) = (HalfAngle(start), HalfAngle(Tip));
        var middle = (start + Tip) / 2;
        var mid = HalfAngle(middle);
        var past = inner - from > 1e-6;
        var straight = start - inner > 1e-6;
        var end = past ? from : inner;
        List<SketchCurve> curves = [];
        if (past)
        {
            curves.Add(new SketchLineCurve(At(from, -a), At(inner, -a)));
        }

        if (straight)
        {
            curves.Add(new SketchLineCurve(At(inner, -a), At(start, -a)));
        }

        curves.Add(new SketchArcCurve(At(start, -a), At(Tip, -b), At(middle, -mid)));
        curves.Add(new SketchArcCurve(At(Tip, -b), At(Tip, b), At(Tip, 0)));
        curves.Add(new SketchArcCurve(At(Tip, b), At(start, a), At(middle, mid)));
        if (straight)
        {
            curves.Add(new SketchLineCurve(At(start, a), At(inner, a)));
        }

        if (past)
        {
            curves.Add(new SketchLineCurve(At(inner, a), At(from, a)));
        }

        curves.Add(new SketchArcCurve(At(end, a), At(end, -a), At(end, 0)));
        return new SketchLoop(curves);
    }

    /// <summary>The whole toothed outline, tip arcs and roots included (for drawings and extents).</summary>
    public IReadOnlyList<PlanePoint> Outline(double turn = 0)
    {
        var (a, b) = (HalfAngle(Tip), HalfAngle(FlankFrom));

        // Enough points that a long sweep round the axis (a worm of one start) stays smooth
        static int For(double angle) => Math.Max(6, (int)Math.Ceiling(Math.Abs(angle) / 0.05));
        var (flank, over, along) = (For(b - a), For(2 * a), For(Pitch - (2 * b)));
        var points = new List<PlanePoint>();
        for (var k = 0; k < Count; k++)
        {
            var centre = (k * Pitch) + turn;

            // Up one flank, over the tip, down the other, along the root to the next tooth
            points.Add(At(Root, centre - b));
            for (var i = 0; i <= flank; i++)
            {
                var r = FlankFrom + ((Tip - FlankFrom) * i / flank);
                points.Add(At(r, centre - HalfAngle(r)));
            }

            for (var i = 1; i < over; i++)
            {
                points.Add(At(Tip, centre - a + (2 * a * i / over)));
            }

            for (var i = flank; i >= 0; i--)
            {
                var r = FlankFrom + ((Tip - FlankFrom) * i / flank);
                points.Add(At(r, centre + HalfAngle(r)));
            }

            var gap = Pitch - (2 * b);
            for (var i = 0; i < along; i++)
            {
                points.Add(At(Root, centre + b + (gap * i / along)));
            }
        }

        return points;
    }

    /// <summary>How far the tips reach along +X, +Y, -X and -Y while turning from 0 to <paramref name="twist"/>
    /// radians, at radius <paramref name="tip"/>.</summary>
    public (double PlusX, double PlusY, double MinusX, double MinusY) Reach(double tip, double twist)
    {
        var half = HalfAngle(tip);
        double Along(double direction)
        {
            var nearest = Math.PI;
            for (var k = 0; k < Count; k++)
            {
                var low = (k * Pitch) - half + Math.Min(0, twist);
                var width = (2 * half) + Math.Abs(twist);
                var from = (direction - low) % (2 * Math.PI);
                from = from < 0 ? from + (2 * Math.PI) : from;
                nearest = Math.Min(nearest, from <= width ? 0 : Math.Min(from - width, (2 * Math.PI) - from));
            }

            return tip * Math.Cos(nearest);
        }

        return (Along(0), Along(Math.PI / 2), Along(Math.PI), Along(3 * Math.PI / 2));
    }

    /// <summary>The area of one space that lies inside radius <paramref name="radius"/>, mm².</summary>
    public double SpaceAreaWithin(double radius)
    {
        const int Steps = 64;
        if (radius <= Root)
        {
            return 0;
        }

        // The angle the space covers at a radius, times r dr; the flank is the same arc the loop draws
        var flank = (SketchArcCurve)Space(Tip).Curves[0];
        var (centre, r, _, _) = SketchGeometry.Arc(flank);
        var distance = Math.Sqrt((centre.X * centre.X) + (centre.Y * centre.Y));
        var bearing = Math.Atan2(centre.Y, centre.X);
        double Width(double at, double near)
        {
            var cos = Math.Clamp(((at * at) + (distance * distance) - (r * r)) / (2 * at * distance), -1, 1);
            var (one, other) = (bearing + Math.Acos(cos), bearing - Math.Acos(cos));
            static double Off(double x, double y) => Math.Abs(Math.IEEERemainder(x - y, 2 * Math.PI));
            var half = Off(one, near) < Off(other, near) ? one : other;
            return Pitch - (2 * Math.IEEERemainder(half, 2 * Math.PI));
        }

        double Integral(double from, double to, Func<double, double> width)
        {
            if (to <= from)
            {
                return 0;
            }

            var step = (to - from) / Steps;
            var sum = 0.0;
            for (var i = 0; i <= Steps; i++)
            {
                var at = from + (step * i);
                var weight = i is 0 or Steps ? 1 : i % 2 == 1 ? 4 : 2; // Simpson
                sum += weight * width(at) * at;
            }

            return sum * step / 3;
        }

        var radial = Pitch - (2 * HalfAngle(FlankFrom));
        return Integral(Root, Math.Min(radius, FlankFrom), _ => radial)
            + Integral(FlankFrom, Math.Min(radius, Tip), at => Width(at, HalfAngle(at)));
    }

    private static PlanePoint At(double r, double angle) => new(r * Math.Cos(angle), r * Math.Sin(angle));
}
