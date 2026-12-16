using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Fasteners;

/// <summary>
/// Dowel pin as a recipe (port of the macro's BuildPin): a cylinder from z = 0 to -L with a 45 degree
/// chamfer on both ends. The mate reference is the cylinder only, as in the macro.
/// </summary>
public static class PinRecipe
{
    public static PartRecipe Build(FastenerEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (!evaluation.IsValid || evaluation.Spec is not PinSpec spec)
        {
            throw new ArgumentException("Not a valid dowel pin: " + string.Join(" ", evaluation.Problems), nameof(evaluation));
        }

        var r = spec.D / 2;
        var end = -spec.Length;
        var ops = new List<RecipeOperation>
        {
            new RevolveProfile("Body", [new(end, 0), new(0, 0), new(0, r), new(end, r)]),
            HexHeadRecipe.ChamferEnd("End Chamfer 1", end, outward: -1, r, spec.Chamfer),
            HexHeadRecipe.ChamferEnd("End Chamfer 2", 0, outward: 1, r, spec.Chamfer),
            new MateReference("Fastener", SeatingFaceZ: null, CylinderRadiusMm: r, MateAlignment.Any),
        };

        return new PartRecipe(evaluation.Description, ops, evaluation.Properties, Expected(spec), spec.Material);
    }

    /// <summary>Exact volume and extents (the chamfered section is a plain revolved polygon).</summary>
    public static ExpectedGeometry Expected(PinSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var r = spec.D / 2;
        var c = spec.Chamfer;
        var end = -spec.Length;
        var section = new RevolveProfile("Section",
            [new(end, 0), new(0, 0), new(0, r - c), new(-c, r), new(end + c, r), new(end, r - c)]);
        return new ExpectedGeometry(section.Volume(), new Box3(-r, -r, end, r, r, 0));
    }
}
