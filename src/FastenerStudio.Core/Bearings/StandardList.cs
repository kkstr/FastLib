using System.Globalization;
using FastenerStudio.Core.Bearings.Catalogue;

namespace FastenerStudio.Core.Bearings;

/// <summary>
/// A supplier's standard bearings, listed and searched as a catalogue is, for one whose catalogue the program
/// doesn't hold: the ISO sizes under its designations. It has no load ratings, speeds or masses.
/// </summary>
public sealed class StandardList
{
    private readonly List<(CatalogueItem Item, BearingRequest Request)> _entries = [];
    private readonly List<CatalogueChapter> _chapters = [];

    public StandardList(string supplierId)
    {
        var supplier = BearingSupplier.Find(supplierId)
            ?? throw new ArgumentException($"Unknown supplier '{supplierId}'.", nameof(supplierId));

        var table = 0;
        foreach (var type in BearingData.Types.OrderBy(t => Chapter(t.Kind)))
        {
            var chapter = Chapter(type.Kind);
            var styles = new List<CatalogueStyle>();
            for (var s = 0; s < type.Series.Count; s++, table++)
            {
                var series = type.Series[s];
                var section = string.Create(CultureInfo.InvariantCulture, $"{chapter}.{s + 1}");
                var before = _entries.Count;
                for (var row = 0; row < series.Sizes.Count; row++)
                {
                    var size = series.Sizes[row];
                    var closures = supplier.ClosuresFor(type);
                    for (var c = 0; c < closures.Count; c++)
                    {
                        // With rings whatever the build options, as a catalogue bearing is
                        var request = new BearingRequest(supplier.Id, type.Id, series.Key, size.BoreCode, closures[c].Id, Rings: true);
                        var sealing = closures[c].Id == "noncontact" ? "seals" : closures[c].Id;
                        _entries.Add((new CatalogueItem(table, row, c, BearingEvaluator.Evaluate(request).Designation, false,
                            section, size.Bore, size.Outside, size.Width, null, null, null, null, sealing, false), request));
                    }
                }

                styles.Add(new CatalogueStyle(section, series.Label, _entries.Count - before));
            }

            _chapters.Add(new CatalogueChapter(chapter, type.Label, styles));
        }
    }

    public int Count => _entries.Count;

    public IEnumerable<CatalogueItem> Items => _entries.Select(e => e.Item);

    public IReadOnlyList<CatalogueChapter> Chapters() => _chapters;

    public CatalogueMatches Search(CatalogueQuery query) => CatalogueIndex.Search(_entries.Select(e => e.Item), query);

    /// <summary>A bearing of the list and what builds it (before the build options); null if there is none.</summary>
    public (CatalogueDetail Detail, BearingRequest Request)? Find(int table, int row, int index)
    {
        var found = _entries.FindIndex(e => e.Item.Table == table && e.Item.Row == row && e.Item.Index == index);
        if (found < 0)
        {
            return null;
        }

        var (item, request) = _entries[found];
        var evaluation = BearingEvaluator.Evaluate(request);
        static CatalogueFigure Figure(string label, string symbol, double value) =>
            new(label, symbol, "mm", value.ToString("0.###", CultureInfo.InvariantCulture));
        var thrust = evaluation.Type!.Kind == BearingKind.Thrust;
        List<CatalogueFigure> figures =
        [
            Figure("Bore", "d", evaluation.Bore),
            Figure("Outside diameter", "D", evaluation.Outside),
            Figure(thrust ? "Height" : "Width", thrust ? "H" : "B", evaluation.Width),
            Figure("Corner radius", "r1,2 min", evaluation.CornerRadius),
        ];
        var sameLine = _entries.Where(e => e.Item.Table == table && e.Item.Row == row && e.Item.Index != index).Select(e => e.Item);
        return (new CatalogueDetail(item, evaluation.Type.Label, 0, figures, [.. sameLine], "NSK"), request);
    }

    // The chapter of SKF's catalogue that holds the type, so both lists group alike
    private static int Chapter(BearingKind kind) => kind switch
    {
        BearingKind.DeepGroove => 1,
        BearingKind.AngularContact => 3,
        BearingKind.Thrust => 5,
        _ => 6,
    };
}
