using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Profiles;

/// <summary>The recipe of a weldment profile: one sketch on the Front Plane, its custom properties, and
/// what the sketch should measure.</summary>
public static class ProfileRecipe
{
    /// <summary>The sketch's name; it is what gets selected when the library feature part is saved.</summary>
    public const string SketchName = "Profile";

    public static PartRecipe Build(ProfileEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (!evaluation.IsValid || evaluation.Outline is not { } outline)
        {
            throw new InvalidOperationException("The profile has problems: " + string.Join(" ", evaluation.Problems));
        }

        var loops = outline.Loops.Select(l =>
        {
            ProfileGeometry.TryCurves(l, out var curves);
            return new SketchLoop(curves, l.Construction);
        }).ToList();

        var expected = new ExpectedSketch(
            loops.Sum(l => l.Curves.Count),
            outline.Loops.Where(l => !l.Construction).Sum(ProfileGeometry.Length),
            outline.Loops.Where(l => l.Construction).Sum(ProfileGeometry.Length),
            ProfileGeometry.ExactArea(outline.Loops));

        return new PartRecipe(
            evaluation.Description,
            [new ProfileSketch(SketchName, loops, evaluation.PiercePoints)],
            evaluation.Properties.ToDictionary(p => p.Name, p => p.Value))
        {
            FileStem = evaluation.FileStem,
            ExpectedSketch = expected,
        };
    }
}
