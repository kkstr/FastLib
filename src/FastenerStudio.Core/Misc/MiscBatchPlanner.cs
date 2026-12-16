using FastenerStudio.Core.Batch;

namespace FastenerStudio.Core.Misc;

/// <param name="From">First size key of the range, or null for the first size.</param>
/// <param name="To">Last size key of the range, or null for the last size.</param>
public sealed record MiscBatchRequest(string TypeId, string? From = null, string? To = null, string? Material = null);

/// <summary>Standard sizes of one type, from one size to another, in one material.</summary>
public static class MiscBatchPlanner
{
    public static IReadOnlyList<BatchItem> Plan(MiscBatchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (MiscData.Find(request.TypeId) is not { } type)
        {
            return [];
        }

        var keys = type.Sizes.Select(s => s.Key).ToList();
        var first = request.From is null ? 0 : keys.IndexOf(request.From);
        var last = request.To is null ? keys.Count - 1 : keys.IndexOf(request.To);
        if (first < 0 || last < 0)
        {
            return [];
        }

        if (first > last)
        {
            (first, last) = (last, first);
        }

        return
        [
            .. type.Sizes.Skip(first).Take(last - first + 1)
                .Select(size => Item(MiscEvaluator.Evaluate(new MiscRequest(type.Id, size.Key, Material: request.Material)))),
        ];
    }

    private static BatchItem Item(MiscEvaluation evaluation)
    {
        var fileName = evaluation.FileStem.Length > 0 ? evaluation.FileStem + ".SLDPRT" : "";
        var label = fileName.Length > 0 ? fileName : string.Join(" ", evaluation.Problems);
        return new BatchItem(label, fileName, evaluation.Problems, () => MiscRecipe.Build(evaluation));
    }
}
