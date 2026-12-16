using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Fasteners;

/// <summary>
/// Washer as a recipe (port of the macro's BuildWasher): a ring from z = 0 to h, plus the outer chamfer on
/// the top face for ISO 7090. The mate reference seats on the plain face at z = 0.
/// </summary>
public static class WasherRecipe
{
    public static PartRecipe Build(FastenerEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (!evaluation.IsValid || evaluation.Spec is not WasherSpec spec)
        {
            throw new ArgumentException("Not a valid washer: " + string.Join(" ", evaluation.Problems), nameof(evaluation));
        }

        var ri = spec.InsideDiameter / 2;
        var ro = spec.OutsideDiameter / 2;
        var h = spec.Thickness;
        var ops = new List<RecipeOperation>
        {
            new RevolveProfile("Washer", [new(0, ri), new(h, ri), new(h, ro), new(0, ro)]),
        };
        if (spec.Chamfered)
        {
            ops.Add(HexHeadRecipe.FaceChamfer("Chamfer", h, 1, ro - Washers.ChamferWidth(spec), ro, Washers.ChamferAngleDeg));
        }

        ops.Add(new MateReference("Fastener", SeatingFaceZ: 0, CylinderRadiusMm: ri, MateAlignment.AntiAligned));
        return new PartRecipe(evaluation.Description, ops, evaluation.Properties, Expected(spec), spec.Material);
    }

    /// <summary>Exact volume and extents (the chamfered section is a plain revolved polygon).</summary>
    public static ExpectedGeometry Expected(WasherSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var ri = spec.InsideDiameter / 2;
        var ro = spec.OutsideDiameter / 2;
        var h = spec.Thickness;
        IReadOnlyList<ProfilePoint> section = spec.Chamfered
            ? [new(0, ri), new(h, ri), new(h, ro - Washers.ChamferWidth(spec)), new(h / 2, ro), new(0, ro)]
            : [new(0, ri), new(h, ri), new(h, ro), new(0, ro)];
        return new ExpectedGeometry(new RevolveProfile("Section", section).Volume(), new Box3(-ro, -ro, 0, ro, ro, h));
    }
}
