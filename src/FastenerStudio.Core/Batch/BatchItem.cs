using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Batch;

/// <summary>One part of a batch.</summary>
/// <param name="Label">What to call it in progress and problem lists.</param>
/// <param name="FileName">With extension, or "" when the part has no name (it is invalid).</param>
/// <param name="Problems">Why it can't be built; empty when it can.</param>
/// <param name="CreateRecipe">Only called when there are no problems.</param>
public sealed record BatchItem(string Label, string FileName, IReadOnlyList<string> Problems, Func<PartRecipe> CreateRecipe)
{
    /// <summary>Folder under the batch folder (created when needed), or "".</summary>
    public string SubFolder { get; init; } = "";

    /// <summary>After saving a weldment profile, insert it as a structural member to prove it works.</summary>
    public bool TestMember { get; init; }

    /// <summary>What files of this part were called before the names were changed, or "". Those are left where they are.</summary>
    public string EarlierFileName { get; init; } = "";

    /// <summary>The evaluation behind a fastener item.</summary>
    public FastenerEvaluation? Fastener { get; init; }

    public bool IsValid => Problems.Count == 0;

    /// <summary>The same part saved with another CAD system's extension, e.g. ".ipt".</summary>
    public BatchItem WithExtension(string extension) =>
        FileName.Length == 0 ? this : this with { FileName = Path.ChangeExtension(FileName, extension) };

    public static BatchItem For(FastenerEvaluation evaluation, string? label = null)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        var fileName = evaluation.FileStem.Length > 0 ? evaluation.FileStem + ".SLDPRT" : "";
        return new BatchItem(label ?? fileName, fileName, evaluation.Problems, () => FastenerCatalog.BuildRecipe(evaluation))
        {
            Fastener = evaluation,
        };
    }
}
