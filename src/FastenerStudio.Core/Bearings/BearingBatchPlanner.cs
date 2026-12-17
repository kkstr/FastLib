using FastenerStudio.Core.Batch;

namespace FastenerStudio.Core.Bearings;

/// <param name="Series">One series, or null for every series of the type.</param>
public sealed record BearingBatchRequest(string Supplier, string TypeId, string? Series = null, string Closure = "open",
    string? Material = null, bool Internals = false, bool Seals = false);

/// <summary>Every size of a series (or of a whole type), as in the macro.</summary>
public static class BearingBatchPlanner
{
    /// <param name="internals">Whether the CAD system can build balls and rollers (higher detail only).</param>
    public static IReadOnlyList<BatchItem> Plan(BearingBatchRequest request, bool internals = true)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (BearingData.Find(request.TypeId) is not { } type)
        {
            return [];
        }

        return
        [
            .. from series in type.Series
               where string.IsNullOrEmpty(request.Series) || series.Key == request.Series
               from size in series.Sizes
               select Item(BearingEvaluator.Evaluate(
                   new BearingRequest(request.Supplier, type.Id, series.Key, size.BoreCode, request.Closure, request.Material,
                       request.Internals, request.Seals)), internals),
        ];
    }

    private static BatchItem Item(BearingEvaluation evaluation, bool internals)
    {
        var fileName = evaluation.FileStem.Length > 0 ? evaluation.FileStem + ".SLDPRT" : "";
        var label = fileName.Length > 0 ? fileName : string.Join(" ", evaluation.Problems);
        return new BatchItem(label, fileName, evaluation.Problems, () => BearingRecipe.Build(evaluation, internals));
    }
}
