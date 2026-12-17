namespace FastenerStudio.Core.Recipes;

/// <summary>
/// The space between two gear teeth, cut through a blank about model Z and repeated round it. The loop lies in
/// the XY plane at z = 0 and is cut to <see cref="Depth"/>; with a twist it is swept along Z, turning as it
/// goes (a helical gear, or the thread of a worm).
/// </summary>
/// <param name="Space">One tooth space. It reaches past the blank, so its outer edge cuts nothing.</param>
/// <param name="TwistDegrees">Turn over the depth, positive anticlockwise looking down from +Z (right hand).</param>
/// <param name="Count">Spaces round the circle: the teeth of a gear, the starts of a worm.</param>
public sealed record ToothCut(string Name, SketchLoop Space, double Depth, int Count, double TwistDegrees = 0)
    : RecipeOperation(Name)
{
    public override IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (Space.Construction || Space.Curves.Count < 3 || Space.Curves.Any(c => c is SketchCircleCurve))
        {
            errors.Add("A tooth space is one closed loop of lines and arcs.");
            return errors;
        }

        for (var i = 0; i < Space.Curves.Count; i++)
        {
            var end = SketchGeometry.End(Space.Curves[i]);
            var next = SketchGeometry.Start(Space.Curves[(i + 1) % Space.Curves.Count]);
            if (Math.Abs(end.X - next.X) > 1e-6 || Math.Abs(end.Y - next.Y) > 1e-6)
            {
                errors.Add($"The loop is open after curve {i}.");
                break;
            }
        }

        if (!double.IsFinite(Depth) || Depth <= 0)
        {
            errors.Add("The depth of cut must be positive.");
        }

        if (!double.IsFinite(TwistDegrees))
        {
            errors.Add("The twist is not a number.");
        }

        if (Count < 1)
        {
            errors.Add("There must be at least one tooth space.");
        }

        return errors;
    }
}
