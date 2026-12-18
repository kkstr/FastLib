using System.Globalization;
using System.Text.RegularExpressions;

namespace FastenerStudio.Core.Bearings.Catalogue;

/// <summary>One bearing of the catalogue, as the list shows it. Figures the table doesn't give are null.</summary>
public sealed record CatalogueItem(
    int Table, int Row, int Index, string Designation, bool Popular, string Section,
    double? Bore, double? Outside, double? Width, double? Dynamic, double? Static, double? Speed, double? Mass,
    string Closure, bool Groove);

/// <summary>What to look for. A range end that is null is open; text ignores spaces and case.</summary>
public sealed record CatalogueQuery(
    int? Chapter = null, string? Section = null, string? Text = null,
    double? BoreMin = null, double? BoreMax = null,
    double? OutsideMin = null, double? OutsideMax = null,
    double? WidthMin = null, double? WidthMax = null,
    string? Closure = null, bool SnapRingGroove = false, bool PopularOnly = false,
    string? Sort = null, bool Descending = false, int Skip = 0, int Take = 100);

public sealed record CatalogueMatches(int Total, IReadOnlyList<CatalogueItem> Items);

public sealed record CatalogueStyle(string Section, string Title, int Count);

public sealed record CatalogueChapter(int Number, string Name, IReadOnlyList<CatalogueStyle> Styles);

/// <summary>A figure from the bearing's table line, with the catalogue's symbol for it.</summary>
public sealed record CatalogueFigure(string Label, string Symbol, string Unit, string Value);

/// <param name="Supplier">Whose catalogue it is from: "SKF" or "NSK".</param>
public sealed record CatalogueDetail(
    CatalogueItem Bearing, string Title, int Page, IReadOnlyList<CatalogueFigure> Figures, IReadOnlyList<CatalogueItem> SameLine,
    string Supplier = "SKF");

/// <summary>Search over a supplier's catalogue, read from the owner's PDF.</summary>
public sealed partial class CatalogueIndex
{
    private static readonly Dictionary<int, string> ChapterNames = new()
    {
        [1] = "Deep groove ball bearings",
        [2] = "Insert bearings",
        [3] = "Angular contact ball bearings",
        [4] = "Self-aligning ball bearings",
        [5] = "Thrust ball bearings",
        [6] = "Cylindrical roller bearings",
        [7] = "Needle roller bearings",
        [8] = "Tapered roller bearings",
        [9] = "Spherical roller bearings",
        [10] = "CARB toroidal roller bearings",
        [11] = "Cylindrical roller thrust bearings",
        [12] = "Needle roller thrust bearings",
        [13] = "Spherical roller thrust bearings",
        [14] = "Cam rollers",
        [15] = "Support rollers",
        [16] = "Cam followers",
        [17] = "Sensor bearing units",
        [18] = "High temperature bearings",
        [20] = "INSOCOAT bearings",
        [21] = "Hybrid bearings",
    };

    private static readonly Dictionary<string, string> Labels = new()
    {
        ["d"] = "Bore",
        ["Fw"] = "Bore under the rollers",
        ["D"] = "Outside diameter",
        ["Ew"] = "Diameter over the rollers",
        ["B"] = "Width",
        ["T"] = "Overall width",
        ["H"] = "Height",
        ["d1"] = "Inner ring shoulder",
        ["d2"] = "Inner ring recess",
        ["D1"] = "Outer ring shoulder",
        ["D2"] = "Outer ring recess",
        ["D3"] = "Snap ring groove diameter",
        ["D4"] = "Snap ring diameter, fitted",
        ["b"] = "Groove width",
        ["f"] = "Snap ring thickness",
        ["r1,2 min"] = "Corner radius",
        ["r3,4 min"] = "Corner radius, thrust face",
        ["r0 max"] = "Groove corner radius",
        ["C0"] = "Static load rating",
        ["Pu"] = "Fatigue load limit",
        ["da min"] = "Shaft shoulder, smallest",
        ["da max"] = "Shaft shoulder, largest",
        ["Da min"] = "Housing shoulder, smallest",
        ["Da max"] = "Housing shoulder, largest",
        ["db min"] = "Shaft shoulder, other side, smallest",
        ["Db min"] = "Housing recess, smallest",
        ["ba min"] = "Recess width, smallest",
        ["Ca max"] = "Face to recess, largest",
        ["ra max"] = "Fillet radius, largest",
        ["rb max"] = "Fillet radius, other face, largest",
        ["kr"] = "Minimum load factor",
        ["f0"] = "Calculation factor",
    };

    private readonly BearingCatalogue _catalogue;
    private readonly List<CatalogueItem> _items = [];

    private readonly bool _nsk;

    public CatalogueIndex(BearingCatalogue catalogue, string supplier = "SKF")
    {
        ArgumentNullException.ThrowIfNull(catalogue);
        ArgumentNullException.ThrowIfNull(supplier);
        _catalogue = catalogue;
        Supplier = supplier;
        _nsk = supplier == "NSK";
        for (var t = 0; t < catalogue.Tables.Count; t++)
        {
            Add(t, catalogue.Tables[t]);
        }
    }

    public int Count => _items.Count;

    public string Supplier { get; }

    public IReadOnlyList<CatalogueChapter> Chapters() =>
        [.. _items.GroupBy(i => CatalogueReader.Chapter(i.Section)).OrderBy(g => g.Key).Select(chapter => new CatalogueChapter(
            chapter.Key,
            ChapterNames.GetValueOrDefault(chapter.Key, $"Chapter {chapter.Key}"),
            [.. chapter.GroupBy(i => i.Section)
                .OrderBy(g => int.Parse(g.Key.Split('.')[1], CultureInfo.InvariantCulture))
                .Select(g => new CatalogueStyle(g.Key, _catalogue.Tables[g.First().Table].Title, g.Count()))]))];

    public CatalogueMatches Search(CatalogueQuery query) => Search(_items, query);

    /// <summary>The same search over any list of bearings.</summary>
    public static CatalogueMatches Search(IEnumerable<CatalogueItem> items, CatalogueQuery query)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(query);
        var text = Squash(query.Text);
        var found = items.Where(i =>
                (query.Chapter is null || CatalogueReader.Chapter(i.Section) == query.Chapter)
                && (string.IsNullOrEmpty(query.Section) || i.Section == query.Section)
                && (text.Length == 0 || Squash(i.Designation).Contains(text, StringComparison.OrdinalIgnoreCase))
                && Within(i.Bore, query.BoreMin, query.BoreMax)
                && Within(i.Outside, query.OutsideMin, query.OutsideMax)
                && Within(i.Width, query.WidthMin, query.WidthMax)
                && (string.IsNullOrEmpty(query.Closure) || i.Closure == query.Closure)
                && (!query.SnapRingGroove || i.Groove)
                && (!query.PopularOnly || i.Popular))
            .ToList();

        Func<CatalogueItem, double?> key = query.Sort switch
        {
            "outside" => i => i.Outside,
            "width" => i => i.Width,
            "dynamic" => i => i.Dynamic,
            "static" => i => i.Static,
            "speed" => i => i.Speed,
            "mass" => i => i.Mass,
            _ => i => i.Bore,
        };
        // Bearings without the figure go last whichever way round
        var ordered = found.OrderBy(i => key(i) is null);
        var sorted = query.Sort == "designation"
            ? query.Descending
                ? ordered.ThenByDescending(i => i.Designation, StringComparer.OrdinalIgnoreCase)
                : ordered.ThenBy(i => i.Designation, StringComparer.OrdinalIgnoreCase)
            : (query.Descending ? ordered.ThenByDescending(key) : ordered.ThenBy(key))
                .ThenBy(i => i.Outside).ThenBy(i => i.Width).ThenBy(i => i.Designation, StringComparer.OrdinalIgnoreCase);
        return new CatalogueMatches(found.Count, [.. sorted.Skip(Math.Max(0, query.Skip)).Take(Math.Clamp(query.Take, 1, 500))]);
    }

    /// <summary>The bearing of exactly this designation and size; null if the catalogue has none. A near match
    /// is another variant, with its own ratings, so it doesn't count. Spaces don't: NSK prints "7204 B" for what
    /// is also written "7204B".</summary>
    public CatalogueDetail? Named(string designation, double bore, double outside, double width)
    {
        var item = _items.Find(i => Squash(i.Designation) == Squash(designation)
            && Within(i.Bore, bore - 0.01, bore + 0.01)
            && Within(i.Outside, outside - 0.01, outside + 0.01)
            && Within(i.Width, width - 0.01, width + 0.01));
        return item is null ? null : Detail(item.Table, item.Row, item.Index);
    }

    public CatalogueDetail? Detail(int table, int row, int index)
    {
        var item = _items.Find(i => i.Table == table && i.Row == row && i.Index == index);
        if (item is null)
        {
            return null;
        }

        var sheet = _catalogue.Tables[table];
        var line = sheet.Rows[row];
        var named = line.Designations.Select(d => d.Column).ToHashSet();
        var speeds = 0;
        var figures = new List<CatalogueFigure>();
        for (var i = 0; i < sheet.Columns.Count; i++)
        {
            var column = sheet.Columns[i];
            var reference = column.Unit == "r/min" && speeds++ == 0 && sheet.Columns.Count(c => c.Unit == "r/min") > 1;
            if (named.Contains(i) || line.Values[i] is not { } value || value is "–" or "-")
            {
                continue;
            }

            // NSK's columns say themselves which speed they are
            var label = _nsk && column.Unit == "r/min" ? column.Title : Label(sheet, column, reference);
            // Every mass is shown in grams, as SOLIDWORKS' MMGS unit system does
            if (column.Unit == "kg" && TableReader.Number(value) is { } kilograms)
            {
                figures.Add(new CatalogueFigure(label, column.Symbol, "g", Math.Round(kilograms * 1000, 3).ToString("#,##0.###", Spaced)));
                continue;
            }

            figures.Add(new CatalogueFigure(label, column.Symbol, Unit(column.Unit), value));
        }

        return new CatalogueDetail(item, sheet.Title, line.Page, figures,
            [.. _items.Where(i => i.Table == table && i.Row == row && i.Index != index)], Supplier);
    }

    // The catalogue prints 2 685 kN, so a mass in grams is grouped the same way
    private static readonly NumberFormatInfo Spaced = new() { NumberGroupSeparator = " " };

    private static string Unit(string unit) => unit is "–" or "-" ? "" : unit;

    private static string Label(CatalogueTable table, CatalogueColumn column, bool reference) => column switch
    {
        { Unit: "r/min" } => reference ? "Reference speed" : "Limiting speed",
        { Unit: "kN", Symbol: "C" } => "Dynamic load rating",
        { Unit: "kg" or "g" } => "Mass",
        // In the snap ring groove tables C is a length: from the side face to the groove
        { Unit: "mm", Symbol: "C" } when table.Section is "1.3" or "1.5" => "Face to snap ring groove",
        _ => Labels.GetValueOrDefault(column.Symbol, column.Title),
    };

    private void Add(int t, CatalogueTable table)
    {
        var columns = table.Columns;
        int Find(Func<CatalogueColumn, bool> match)
        {
            for (var i = 0; i < columns.Count; i++)
            {
                if (match(columns[i]))
                {
                    return i;
                }
            }

            return -1;
        }

        int Length(params string[] symbols) =>
            symbols.Select(s => Find(c => c.Symbol == s && c.Unit is "mm" or "mm/in." or "in")).FirstOrDefault(i => i >= 0, -1);

        // The sleeve tables give the shaft diameter (d1) first; cam rollers give the outside diameter first
        var bore = columns.Count > 0 && columns[0].Symbol == "d1" ? 0 : Length("d", "Fw");
        var outside = Length("D", "Ew", "F");
        // T and H are overall sizes: beside them B is one part's (a tapered bearing's inner ring, the middle
        // washer of a double direction thrust bearing)
        var width = Length("T", "H", "B", "H1", "U", "B1", "C", "Dw");
        var dynamic = Find(c => c is { Symbol: "C", Unit: "kN" });
        var rating = Find(c => c is { Symbol: "C0", Unit: "kN" });
        // The limiting speed: SKF's last column of speeds. NSK's is the one for grease, or for contact seals
        // (DD, DDU; its non-contact VV run as fast as open) the one for those; its largest thrust bearings have
        // only oil
        var speeds = columns.Select((c, i) => (c.Unit, c.Title, i)).Where(c => c.Unit == "r/min").ToList();
        var speed = speeds.Select(c => c.i).DefaultIfEmpty(-1).Last();
        var grease = speeds.Where(c => c.Title.EndsWith("grease", StringComparison.Ordinal)).Select(c => c.i).DefaultIfEmpty(-1).First();
        var sealedSpeed = speeds.Where(c => c.Title.Contains("seals", StringComparison.Ordinal)).Select(c => c.i).DefaultIfEmpty(-1).First();
        var mass = Find(c => c.Unit is "kg" or "g");

        for (var r = 0; r < table.Rows.Count; r++)
        {
            var row = table.Rows[r];
            double? At(int column) => column < 0 ? null : TableReader.Number(row.Values[column]);
            var weight = At(mass) is { } value && columns[mass].Unit == "g" ? Math.Round(value / 1000, 6) : At(mass);
            for (var d = 0; d < row.Designations.Count; d++)
            {
                var name = row.Designations[d].Name;
                var closure = _nsk ? NskClosure(name, table.Section) : Closure(name);
                var groove = _nsk ? table.Section == "1.1" && NskSnapRing().IsMatch(name) : SnapRing().IsMatch(name);
                var limit = _nsk
                    ? (NskContactSeals().IsMatch(name) ? At(sealedSpeed) : null) ?? At(grease) ?? At(speed)
                    : At(speed);
                _items.Add(new CatalogueItem(t, r, d, name, row.Designations[d].Popular, table.Section,
                    At(bore), At(outside), At(width), At(dynamic), At(rating), limit, weight, closure, groove));
            }
        }
    }

    /// <summary>Every bearing, in catalogue order.</summary>
    public IReadOnlyList<CatalogueItem> Items => _items;

    /// <summary>The bearing on its own that a sleeve unit or a matched pair is made of, from its own style's
    /// table: that is where its shoulders and raceway figures are. Null for other styles, or if not found.</summary>
    public CatalogueDetail? Basic(CatalogueDetail detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        var section = detail.Bearing.Section switch
        {
            "4.2" => "4.1",
            "8.4" or "8.5" or "8.6" => "8.1",
            "9.2" or "9.3" => "9.1",
            "10.2" or "10.3" => "10.1",
            _ => null,
        };
        if (section is null)
        {
            return null;
        }

        var name = CatalogueShape.BasicDesignation(detail.Bearing.Designation);
        var found = _items.FirstOrDefault(i => i.Section == section && i.Designation == name)
            ?? (section == "8.1" ? _items.FirstOrDefault(i => i.Section == "8.2" && i.Designation == name) : null);
        return found is null ? null : Detail(found.Table, found.Row, found.Index);
    }

    /// <summary>From SKF's suffixes: seals or shields on both sides, on one, or neither.</summary>
    public static string Closure(string designation)
    {
        ArgumentNullException.ThrowIfNull(designation);
        return BothSealed().IsMatch(designation) ? "seals"
            : BothShielded().IsMatch(designation) ? "shields"
            : OneSide().IsMatch(designation) ? "one-side"
            : "open";
    }

    // NSK's suffixes, on ball bearings: DD and DDU contact seals, VV non-contact ones, ZZ (ZZS, ZZ1) shields
    private static string NskClosure(string designation, string section) =>
        CatalogueReader.Chapter(section) is not (1 or 3) ? "open"
        : NskSealed().IsMatch(designation) ? "seals"
        : NskShielded().IsMatch(designation) ? "shields"
        : "open";

    private static bool Within(double? value, double? min, double? max) =>
        (min is null && max is null) || (value is { } v && !(v < min) && !(v > max));

    private static string Squash(string? text) => text?.Replace(" ", "", StringComparison.Ordinal) ?? "";

    [GeneratedRegex(@"2(RS1|RSH|RSL|RS|RZ|LS|CS)")]
    private static partial Regex BothSealed();

    [GeneratedRegex(@"[-.]2Z")]
    private static partial Regex BothShielded();

    [GeneratedRegex(@"-(RS1|RSH|RSL|RZ|RS|Z)(NR|N)?(?![A-Z0-9])")]
    private static partial Regex OneSide();

    [GeneratedRegex(@"(VV|DDU?)$")]
    private static partial Regex NskSealed();

    [GeneratedRegex(@"DDU?$")]
    private static partial Regex NskContactSeals();

    [GeneratedRegex(@"ZZ[S1]?$")]
    private static partial Regex NskShielded();

    [GeneratedRegex(@"\dNR?$")]
    private static partial Regex NskSnapRing();

    [GeneratedRegex(@"( N|NR|ZN)$")]
    private static partial Regex SnapRing();
}
