using System.Globalization;

namespace FastenerStudio.Core.Bearings;

/// <param name="Supplier">"skf" or "nsk".</param>
/// <param name="TypeId">A <see cref="BearingType.Id"/>.</param>
/// <param name="Series">A <see cref="BearingSeries.Key"/>.</param>
/// <param name="BoreCode">00 to 20.</param>
/// <param name="Closure">A <see cref="BearingClosure.Id"/>.</param>
/// <param name="Internals">With rings, balls or rollers and their cage.</param>
/// <param name="Seals">With rings and shaped seals or shields. Either of these builds the bearing as
/// <see cref="BearingDetail"/> does; neither, as the plain envelope.</param>
/// <param name="Rings">With rings even when neither is asked for, as a bearing picked from a list is.</param>
/// <remarks>There are no sizes to choose: a bearing is only made in its ISO boundary dimensions.</remarks>
public sealed record BearingRequest(string Supplier, string TypeId, string Series, int BoreCode, string Closure = "open",
    string? Material = null, bool Internals = false, bool Seals = false,
    bool Rings = false);

/// <summary>Everything about one bearing: what to show, what to build, what to write into the part.</summary>
public sealed record BearingEvaluation
{
    public IReadOnlyList<string> Problems { get; init; } = [];
    public bool IsValid => Problems.Count == 0;

    /// <summary>Where the part departs from the standard sizes; never blocks a build.</summary>
    public IReadOnlyList<string> Deviations { get; init; } = [];
    public string Supplier { get; init; } = "";
    public BearingType? Type { get; init; }
    public string Designation { get; init; } = "";
    public string Standard { get; init; } = "";
    public string FileStem { get; init; } = "";
    public string Description { get; init; } = "";
    public string Material { get; init; } = "";
    public double Bore { get; init; }
    public double Outside { get; init; }
    public double Width { get; init; }
    public double CornerRadius { get; init; }
    public string Closure { get; init; } = "open";
    public bool Internals { get; init; }
    public bool Seals { get; init; }

    /// <summary>Built with rings rather than as the plain envelope.</summary>
    public bool Detailed { get; init; }
    public IReadOnlyDictionary<string, string> Properties { get; init; } = new Dictionary<string, string>();
}

/// <summary>Validation, naming and properties, following BearingGenerator.bas.</summary>
public static class BearingEvaluator
{
    public const string DefaultMaterial = "Alloy Steel";

    public static BearingEvaluation Evaluate(BearingRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        static BearingEvaluation Fail(string problem) => new() { Problems = [problem] };

        if (BearingSupplier.Find(request.Supplier) is not { } supplier)
        {
            return Fail($"Unknown supplier '{request.Supplier}'.");
        }

        if (BearingData.Find(request.TypeId) is not { } type)
        {
            return Fail($"Unknown bearing type '{request.TypeId}'.");
        }

        if (type.FindSeries(request.Series) is not { } series)
        {
            return Fail($"'{request.Series}' is not a series of this type.");
        }

        if (series.Find(request.BoreCode) is not { } size)
        {
            return Fail($"There is no bore code {request.BoreCode:00} in this series.");
        }

        if (supplier.ClosuresFor(type).FirstOrDefault(c => c.Id == request.Closure) is not { } closure)
        {
            return Fail($"{supplier.Name} has no '{request.Closure}' version of this type.");
        }

        var thrust = type.Kind == BearingKind.Thrust;
        var detailed = request.Internals || request.Seals || request.Rings;
        var (bore, outside, width, radius) = (size.Bore, size.Outside, size.Width, size.CornerRadius);

        var designation = supplier.Designation(type, series, size.BoreCode, closure);
        // Supplier first: both suppliers call it 6204, and SOLIDWORKS can't open two files of one name.
        var stem = supplier.Name + "_"
            + designation.Replace("NU ", "NU", StringComparison.Ordinal).Replace(" B", "-B", StringComparison.Ordinal)
            + (detailed ? "_DETAIL" : "_SIMPLE"); // both can be open, and neither saves over the other
        var description = $"{type.DescriptionName} {designation} {Short(bore)}x{Short(outside)}x{Short(width)} ({(detailed ? "REPRESENTATIVE" : "SIMPLIFIED")})";
        var material = string.IsNullOrWhiteSpace(request.Material) ? DefaultMaterial : request.Material.Trim();
        List<string> deviations = [];
        if (!material.Equals(DefaultMaterial, StringComparison.OrdinalIgnoreCase))
        {
            deviations.Add($"Material is {material}; bearings are normally {DefaultMaterial}.");
        }

        var properties = new Dictionary<string, string>
        {
            ["Description"] = description,
            ["Standard"] = type.Standard,
            ["Designation"] = designation,
            ["Supplier"] = supplier.Name,
            ["Type"] = type.Label,
            ["Bore"] = Fixed(bore),
            ["OutsideDiameter"] = Fixed(outside),
            [thrust ? "Height" : "Width"] = Fixed(width),
            ["CornerRadius"] = Fixed(radius),
            ["Tolerance"] = type.Tolerance,
        };
        if (type.Kind == BearingKind.DeepGroove)
        {
            properties["Seals"] = closure.Property;
        }

        properties["Model"] = detailed ? "Representative detail" : "Simplified envelope";
        properties["PartNo"] = stem;

        return new BearingEvaluation
        {
            Deviations = deviations,
            Supplier = supplier.Id,
            Type = type,
            Designation = designation,
            Standard = type.Standard,
            FileStem = stem,
            Description = description,
            Material = material,
            Bore = bore,
            Outside = outside,
            Width = width,
            CornerRadius = radius,
            Closure = closure.Id,
            Internals = request.Internals,
            Seals = request.Seals,
            Detailed = detailed,
            Properties = properties,
        };
    }

    private static string Short(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Fixed(double value) => value.ToString("0.0##", CultureInfo.InvariantCulture);
}
