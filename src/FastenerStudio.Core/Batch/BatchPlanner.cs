using FastenerStudio.Core.Fasteners;

namespace FastenerStudio.Core.Batch;

/// <summary>What to generate: one fastener type with the current settings, over a range of sizes.</summary>
/// <param name="Template">The settings (type, grade, thread, options, material). Its size, pitch, length
/// and dimension overrides are ignored: a batch is standard parts only, as in the macro.</param>
/// <param name="IncludeFine">Also the standard fine pitches, for types that have a fine-pitch standard.</param>
/// <param name="FromSize">First size, or null for the smallest.</param>
/// <param name="ToSize">Last size, or null for the largest.</param>
public sealed record BatchRequest(FastenerRequest Template, bool IncludeFine = false, string? FromSize = null, string? ToSize = null);

/// <summary>What a batch would do in the output folder.</summary>
/// <param name="New">Valid parts with no file yet.</param>
/// <param name="Replaceable">Valid parts whose file exists and can be replaced.</param>
/// <param name="ReadOnly">Parts whose file is read-only and will be left alone.</param>
public sealed record BatchFolderState(int New, int Replaceable, int ReadOnly);

/// <summary>
/// The list of parts in a batch: every size, pitch and standard length of one type
/// (port of the macro's RunBatch loops and MinLength / MaxLength).
/// </summary>
public static class BatchPlanner
{
    public static IReadOnlyList<BatchItem> Plan(BatchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Template);
        if (FastenerTypes.Find(request.Template.TypeId) is not { } type)
        {
            return [];
        }

        var sizes = FastenerTypes.SizesFor(type);
        var first = IndexOf(sizes, request.FromSize) ?? 0;
        var last = IndexOf(sizes, request.ToSize) ?? (sizes.Count - 1);
        if (first > last)
        {
            (first, last) = (last, first);
        }

        var items = new List<BatchItem>();
        for (var i = first; i <= last; i++)
        {
            var size = sizes[i];
            foreach (var pitch in Pitches(type, size, request.IncludeFine))
            {
                IEnumerable<double?> lengths = type.NeedsLength ? HexFasteners.Lengths(type, size).Select(l => (double?)l) : [null];
                foreach (var length in lengths)
                {
                    var evaluation = FastenerCatalog.Evaluate(
                        request.Template with { Size = size.Label, Pitch = pitch, Length = length, Dimensions = null });
                    var label = evaluation.FileStem.Length > 0
                        ? null // the file name
                        : length is { } l ? $"{size.Label} x {HexFasteners.FmtLen(l)}" : size.Label;
                    items.Add(BatchItem.For(evaluation, label));
                }
            }
        }

        return items;
    }

    /// <summary>Counts the parts that are new, replaceable or read-only in the folder.</summary>
    public static BatchFolderState Inspect(IReadOnlyList<BatchItem> items, string folder)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(folder);
        var added = 0;
        var replaceable = 0;
        var readOnly = 0;
        foreach (var item in items.Where(i => i.FileName.Length > 0))
        {
            var file = new FileInfo(BatchRunner.PathFor(folder, item));
            var valid = item.IsValid;
            if (!file.Exists)
            {
                added += valid ? 1 : 0;
            }
            else if (file.IsReadOnly)
            {
                readOnly++;
            }
            else
            {
                replaceable += valid ? 1 : 0;
            }
        }

        return new BatchFolderState(added, replaceable, readOnly);
    }

    /// <summary>The parts that are in the folder under the name such parts had before.</summary>
    public static IReadOnlyList<string> Earlier(IReadOnlyList<BatchItem> items, string folder)
    {
        ArgumentNullException.ThrowIfNull(items);
        return [.. items.Where(i => i.EarlierFileName.Length > 0 && i.EarlierFileName != i.FileName
            && File.Exists(BatchRunner.PathFor(folder, i with { FileName = i.EarlierFileName }))).Select(i => i.EarlierFileName)];
    }

    private static IEnumerable<double?> Pitches(FastenerType type, MetricSize size, bool includeFine)
    {
        yield return null; // coarse
        if (includeFine && type.HasThread && type.FineStandard is not null)
        {
            foreach (var option in HexFasteners.Pitches(type, size).Where(p => p.Kind == PitchKind.Fine))
            {
                yield return option.Value;
            }
        }
    }

    private static int? IndexOf(IReadOnlyList<MetricSize> sizes, string? label)
    {
        for (var i = 0; i < sizes.Count; i++)
        {
            if (sizes[i].Label.Equals(label?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return null;
    }
}
