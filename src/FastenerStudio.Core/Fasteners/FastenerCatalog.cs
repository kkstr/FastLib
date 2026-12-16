using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Fasteners;

/// <summary>One entry point for every fastener family (the API and UI use only this).</summary>
public static class FastenerCatalog
{
    public static FastenerEvaluation Evaluate(FastenerRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return FastenerTypes.Find(request.TypeId) switch
        {
            { IsNut: true } => HexNuts.Evaluate(request),
            { IsWasher: true } => Washers.Evaluate(request),
            { IsSocketScrew: true } => SocketScrews.Evaluate(request),
            { IsSetScrew: true } => SetScrews.Evaluate(request),
            _ => HexFasteners.Evaluate(request),
        };
    }

    public static SizeOptions? Options(string typeId, string sizeLabel)
    {
        var type = FastenerTypes.Find(typeId);
        var size = type is null ? null : FastenerTypes.SizesFor(type).FirstOrDefault(s => s.Label.Equals(sizeLabel, StringComparison.OrdinalIgnoreCase));
        if (type is null || size is null)
        {
            return null;
        }

        if (!type.HasThread)
        {
            return new SizeOptions([], [], 0);
        }

        return type.NeedsLength
            ? new SizeOptions(HexFasteners.Pitches(type, size), HexFasteners.Lengths(type, size), HexFasteners.DefaultLength(type, size))
            : new SizeOptions(HexFasteners.Pitches(type, size), [], 0);
    }

    public static PartRecipe BuildRecipe(FastenerEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        return evaluation.Spec switch
        {
            NutSpec => NutRecipe.Build(evaluation),
            WasherSpec => WasherRecipe.Build(evaluation),
            HexFastenerSpec => HexHeadRecipe.Build(evaluation),
            SocketScrewSpec => SocketScrewRecipe.Build(evaluation),
            SetScrewSpec => SetScrewRecipe.Build(evaluation),
            _ => throw new ArgumentException("Not a valid fastener: " + string.Join(" ", evaluation.Problems), nameof(evaluation)),
        };
    }
}
