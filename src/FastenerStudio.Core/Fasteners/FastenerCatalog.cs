using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Fasteners;

/// <summary>One entry point for every fastener family (the API and UI use only this).</summary>
public static class FastenerCatalog
{
    public static FastenerEvaluation Evaluate(FastenerRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var evaluation = FastenerTypes.Find(request.TypeId) switch
        {
            { IsNut: true } => HexNuts.Evaluate(request),
            { IsWasher: true } => Washers.Evaluate(request),
            { IsSocketScrew: true } => SocketScrews.Evaluate(request),
            { IsSetScrew: true } => SetScrews.Evaluate(request),
            { IsPin: true } => Pins.Evaluate(request),
            _ => HexFasteners.Evaluate(request),
        };
        if (DesignChecker.TooLong(evaluation) is { } problem)
        {
            evaluation = evaluation with { Problems = [.. evaluation.Problems, problem] };
        }

        return evaluation with { Deviations = DesignChecker.Deviations(request, evaluation) };
    }

    public static SizeOptions? Options(string typeId, string sizeLabel)
    {
        var type = FastenerTypes.Find(typeId);
        var size = type is null ? null : FastenerTypes.SizesFor(type).FirstOrDefault(s => s.Label.Equals(sizeLabel, StringComparison.OrdinalIgnoreCase));
        if (type is null || size is null)
        {
            return null;
        }

        IReadOnlyList<PitchOption> pitches = type.HasThread ? HexFasteners.Pitches(type, size) : [];
        return type.NeedsLength
            ? new SizeOptions(pitches, HexFasteners.Lengths(type, size), HexFasteners.DefaultLength(type, size))
            : new SizeOptions(pitches, [], 0);
    }

    public static PartRecipe BuildRecipe(FastenerEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        var recipe = evaluation.Spec switch
        {
            NutSpec => NutRecipe.Build(evaluation),
            WasherSpec => WasherRecipe.Build(evaluation),
            HexFastenerSpec => HexHeadRecipe.Build(evaluation),
            SocketScrewSpec => SocketScrewRecipe.Build(evaluation),
            SetScrewSpec => SetScrewRecipe.Build(evaluation),
            PinSpec => PinRecipe.Build(evaluation),
            _ => throw new ArgumentException("Not a valid fastener: " + string.Join(" ", evaluation.Problems), nameof(evaluation)),
        };
        return recipe with { FileStem = evaluation.FileStem };
    }
}
