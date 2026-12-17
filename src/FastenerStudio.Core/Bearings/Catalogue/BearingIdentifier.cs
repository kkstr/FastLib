using FastenerStudio.Core.Cad;

namespace FastenerStudio.Core.Bearings.Catalogue;

/// <summary>Something in an assembly that is, or may be, a catalogue bearing.</summary>
/// <param name="File">The component's file.</param>
/// <param name="Instances">Every place it is used.</param>
/// <param name="FoundBy">"Properties", "Name and size", "Name" or "Size only".</param>
/// <param name="Certain">False when a person should check it.</param>
/// <param name="Candidates">The likeliest catalogue entries, best first.</param>
/// <param name="TotalCandidates">How many there were.</param>
public sealed record FoundBearing(
    string File, IReadOnlyList<string> Instances, string FoundBy, bool Certain, RoundSize? Size,
    IReadOnlyList<CatalogueItem> Candidates, int TotalCandidates, string? Note);

/// <param name="Checked">Components looked at.</param>
public sealed record IdentifiedBearings(
    string Assembly, IReadOnlyList<FoundBearing> Bearings, int Checked, IReadOnlyList<string> Warnings);

/// <summary>
/// Finds one supplier's bearings among an assembly's components: by their properties, else by a designation
/// in their name (checked against their size), else by size alone. Another supplier's bearing is matched by its
/// name to this one's equivalent.
/// </summary>
public sealed class BearingIdentifier
{
    private const int Shown = 8;
    private const double NameTolerance = 0.1; // mm: a supplier's model against the catalogue
    private const double SizeTolerance = 0.05; // mm: size is all there is to go on

    // Listed again under their sleeve: the bearing on its own is the better answer
    private static readonly string[] Units = ["4.2", "9.2", "9.3", "10.2", "10.3"];

    // A name with one of these in it is meant to be a bearing
    private static readonly string[] BearingWords = ["SKF", "NSK", "BEARING", "BRG"];

    // How other people write a supplier's seals and shields: what ends the name here, and there
    private static readonly Dictionary<string, (string Ours, string[] Theirs)[]> Suffixes = new()
    {
        ["SKF"] =
        [
            // SKF itself has only one of its contact seals for many sizes
            ("2RS1", ["2RS", "2RSH", "DDU", "DD"]), ("2RSH", ["2RS", "2RS1", "DDU", "DD"]), ("2RSL", ["2RS", "2RS1", "DDU", "DD"]),
            ("2RZ", ["VV"]), ("2Z", ["ZZ"]),
        ],
        ["NSK"] =
        [
            ("DDU", ["2RS", "2RS1", "2RSH"]), ("DD", ["2RS", "2RS1", "2RSH"]), ("VV", ["2RZ"]),
            ("ZZ", ["2Z"]), ("ZZ1", ["ZZ", "2Z"]), ("ZZS", ["ZZ", "2Z"]),
        ],
    };

    private readonly IReadOnlyList<CatalogueItem> _items;
    private readonly Dictionary<string, List<CatalogueItem>> _names = [];

    private readonly string _supplier;

    public BearingIdentifier(CatalogueIndex index)
        : this((index ?? throw new ArgumentNullException(nameof(index))).Items, index.Supplier)
    {
    }

    /// <param name="items">The supplier's bearings: its catalogue, or its list of standard sizes.</param>
    /// <param name="supplier">"SKF" or "NSK".</param>
    public BearingIdentifier(IEnumerable<CatalogueItem> items, string supplier)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(supplier);
        _supplier = supplier;
        _items = [.. items.OrderBy(Rank).ThenBy(i => i.Designation.Length).ThenBy(i => i.Section, StringComparer.Ordinal)];
        var aliases = new List<(string Key, CatalogueItem Item)>();
        foreach (var item in _items)
        {
            var key = Squeeze(item.Designation);
            Add(key, item);

            foreach (var (ours, theirs) in Suffixes.GetValueOrDefault(supplier, []))
            {
                if (key.EndsWith(ours, StringComparison.Ordinal))
                {
                    aliases.AddRange(theirs.Select(other => (key[..^ours.Length] + other, item)));
                }
            }
        }

        // Another spelling only stands in where no bearing is spelled that way
        var listed = _names.Keys.ToHashSet();
        foreach (var (key, item) in aliases.Where(a => !listed.Contains(a.Key)))
        {
            Add(key, item);
        }
    }

    public IdentifiedBearings Identify(AssemblyScan scan)
    {
        ArgumentNullException.ThrowIfNull(scan);
        var found = new List<FoundBearing>();
        var count = 0;
        foreach (var component in scan.Components)
        {
            Look(component, false, found, ref count);
        }

        var grouped = found
            .GroupBy(f => (f.File, f.FoundBy, f.Candidates[0].Designation))
            .Select(g => g.First() with { Instances = [.. g.SelectMany(f => f.Instances)] })
            .OrderByDescending(f => f.Certain)
            .ThenBy(f => f.Candidates[0].Designation, StringComparer.OrdinalIgnoreCase);
        return new IdentifiedBearings(scan.Title, [.. grouped], count, scan.Warnings);
    }

    private void Look(ScannedComponent component, bool saidBearing, List<FoundBearing> found, ref int count)
    {
        count++;
        saidBearing |= BearingWords.Any(w => component.File.Contains(w, StringComparison.OrdinalIgnoreCase));
        if ((ByProperties(component) ?? ByName(component, saidBearing)) is { } certain)
        {
            found.Add(certain);
            return;
        }

        // An assembly's parts may say more than the size of the whole
        var before = found.Count;
        foreach (var child in component.Children)
        {
            Look(child, saidBearing, found, ref count);
        }

        if (found.Count == before && BySize(component) is { } sized)
        {
            found.Add(sized);
        }
    }

    private FoundBearing? ByProperties(ScannedComponent component)
    {
        if (!component.Properties.TryGetValue("Designation", out var designation)
            || OtherSupplier(component) is not null
            || !_names.TryGetValue(Squeeze(designation), out var items))
        {
            return null;
        }

        // "60/22" and "6022" squeeze to the same letters: the one spelled the same is meant
        var spelled = items.Where(i => Unspaced(i.Designation).Equals(Unspaced(designation), StringComparison.OrdinalIgnoreCase)).ToList();
        return Result(component, "Properties", true, spelled.Count > 0 ? spelled : items, null);
    }

    /// <summary>The supplier the component's properties name, if it isn't the one being searched.</summary>
    private string? OtherSupplier(ScannedComponent component) =>
        component.Properties.TryGetValue("Supplier", out var supplier) && supplier.Length > 0
        && !supplier.Equals(_supplier, StringComparison.OrdinalIgnoreCase)
            ? supplier
            : null;

    private FoundBearing? ByName(ScannedComponent component, bool saidBearing)
    {
        var words = new string([.. component.File.Select(c => char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : ' ')])
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);

        // The longest run of words that is a designation: "6204 2RS1" before "6204"
        var best = "";
        for (var from = 0; from < words.Length; from++)
        {
            var key = "";
            for (var to = from; to < words.Length && to < from + 6; to++)
            {
                key += words[to];
                if (key.Length > best.Length && key.Length >= 3 && key.Any(char.IsAsciiDigit) && _names.ContainsKey(key))
                {
                    best = key;
                }
            }
        }

        if (best.Length == 0)
        {
            return null;
        }

        var items = _names[best];
        if (component.Size is { } size)
        {
            var agreeing = items.Where(i => Fits(i, size, NameTolerance)).ToList();
            if (agreeing.Count > 0)
            {
                var note = OtherSupplier(component) is { } other
                    ? $"Its properties say {other}: this is {_supplier}’s equivalent."
                    : null;
                return Result(component, "Name and size", true, agreeing, note);
            }

            // A number in a file name is only a bearing if something else says so
            return saidBearing
                ? Result(component, "Name", false, items, "Its measured size is not the catalogue's.")
                : null;
        }

        return saidBearing || best.Length >= 5 ? Result(component, "Name", false, items, "Its size could not be measured.") : null;
    }

    private FoundBearing? BySize(ScannedComponent component)
    {
        if (component.Size is not { } size)
        {
            return null;
        }

        var items = _items.Where(i => !Units.Contains(i.Section) && Fits(i, size, SizeTolerance))
            .DistinctBy(i => i.Designation).ToList();
        return items.Count == 0 ? null : Result(component, "Size only", false, items, "Anything of this size looks the same: check it is a bearing.");
    }

    private static FoundBearing Result(
        ScannedComponent component, string foundBy, bool certain, IReadOnlyList<CatalogueItem> items, string? note)
    {
        var distinct = items.DistinctBy(i => i.Designation).ToList();
        return new FoundBearing(component.File, [component.Name], foundBy, certain, component.Size,
            [.. distinct.Take(Shown)], distinct.Count, note);
    }

    private static bool Fits(CatalogueItem item, RoundSize size, double tolerance) =>
        item is { Bore: { } d, Outside: { } outside, Width: { } width }
        && Math.Abs(d - size.Bore) <= tolerance && Math.Abs(outside - size.Outside) <= tolerance
        && Math.Abs(width - size.Width) <= tolerance;

    private static int Rank(CatalogueItem item) =>
        (Units.Contains(item.Section) ? 4 : 0) + (item.Popular ? 0 : 1);

    private void Add(string key, CatalogueItem item)
    {
        if (!_names.TryGetValue(key, out var items))
        {
            _names[key] = items = [];
        }

        items.Add(item);
    }

    private static string Unspaced(string text) => text.Replace(" ", "", StringComparison.Ordinal);

    private static string Squeeze(string text) =>
        new([.. text.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant)]);
}
