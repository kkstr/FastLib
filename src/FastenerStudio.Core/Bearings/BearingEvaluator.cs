using System.Globalization;
using FastenerStudio.Core.Fasteners;

namespace FastenerStudio.Core.Bearings;

/// <param name="Supplier">"skf" or "nsk".</param>
/// <param name="TypeId">A <see cref="BearingType.Id"/>.</param>
/// <param name="Series">A <see cref="BearingSeries.Key"/>.</param>
/// <param name="BoreCode">00 to 20.</param>
/// <param name="Closure">A <see cref="BearingClosure.Id"/>.</param>
/// <param name="Dimensions">Changed values only ("d", "D", "B", "r"): they make the part custom.</param>
public sealed record BearingRequest(string Supplier, string TypeId, string Series, int BoreCode, string Closure = "open",
    IReadOnlyDictionary<string, double>? Dimensions = null, string? Material = null);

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
    public bool IsCustom { get; init; }
    public double Bore { get; init; }
    public double Outside { get; init; }
    public double Width { get; init; }
    public double CornerRadius { get; init; }
    public IReadOnlyList<DimensionValue> Dimensions { get; init; } = [];
    public IReadOnlyDictionary<string, string> Properties { get; init; } = new Dictionary<string, string>();

    /// <summary>From the supplier file, when it has this designation.</summary>
    public BearingRating? Rating { get; init; }
}

/// <summary>Validation, naming and properties, following BearingGenerator.bas.</summary>
public static class BearingEvaluator
{
    public const string DefaultMaterial = "Alloy Steel";

    public static BearingEvaluation Evaluate(BearingRequest request, SupplierCatalogue? catalogue = null)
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
        double Given(string key, double standard) => request.Dimensions?.TryGetValue(key, out var v) == true ? v : standard;
        DimensionValue Dimension(string key, string label, double standard) => new(key, label, Given(key, standard), standard, Applies: true);
        List<DimensionValue> dimensions =
        [
            Dimension("d", "Bore d", size.Bore),
            Dimension("D", "Outside diameter D", size.Outside),
            Dimension("B", thrust ? "Height H" : "Width B", size.Width),
            Dimension("r", "Corner radius r", size.CornerRadius),
        ];
        var (bore, outside, width, radius) = (dimensions[0].Value, dimensions[1].Value, dimensions[2].Value, dimensions[3].Value);

        var problems = new List<string>();
        if (dimensions.Any(d => !double.IsFinite(d.Value)))
        {
            problems.Add("A dimension is not a number.");
        }
        else if (bore <= 0)
        {
            problems.Add("Enter a bore.");
        }
        else if (outside <= bore + 2)
        {
            problems.Add("Outside diameter must be well over the bore.");
        }
        else if (width <= 0)
        {
            problems.Add("Enter a width / height.");
        }
        else if (radius < 0)
        {
            problems.Add("Corner radius can't be negative.");
        }
        else if (radius >= (outside - bore) / 8 || radius >= width / 4)
        {
            problems.Add("Corner radius is too big for the ring section.");
        }

        var custom = dimensions.Any(d => Math.Abs(d.Value - d.StandardValue) > 0.0005);
        var designation = supplier.Designation(type, series, size.BoreCode, closure);
        // Supplier first: both suppliers call it 6204, and SOLIDWORKS can't open two files of one name.
        var stem = supplier.Name + "_"
            + designation.Replace("NU ", "NU", StringComparison.Ordinal).Replace(" B", "-B", StringComparison.Ordinal)
            + "_SIMPLE" + (custom ? "_CUSTOM" : "");
        var description = $"{type.DescriptionName} {designation} {Short(bore)}x{Short(outside)}x{Short(width)} (SIMPLIFIED)"
            + (custom ? " (CUSTOM)" : "");
        var material = string.IsNullOrWhiteSpace(request.Material) ? DefaultMaterial : request.Material.Trim();
        var rating = catalogue?.Find(designation);
        List<string> deviations =
        [
            .. dimensions.Where(d => Math.Abs(d.Value - d.StandardValue) > 0.0005)
                .Select(d => $"{d.Label}: {Short(d.Value)}, standard is {Short(d.StandardValue)}."),
        ];
        if (!material.Equals(DefaultMaterial, StringComparison.OrdinalIgnoreCase))
        {
            deviations.Add($"Material is {material}; bearings are normally {DefaultMaterial}.");
        }

        var properties = new Dictionary<string, string>
        {
            ["Description"] = description,
            ["Standard"] = custom ? $"Custom (based on {type.Standard})" : type.Standard,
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

        properties["Model"] = "Simplified envelope";
        properties["PartNo"] = stem;

        // Catalogue figures belong to the standard part only.
        if (rating is not null && !custom)
        {
            Add("OrderCode", rating.OrderCode);
            Add("DynamicLoadRating_kN", Number(rating.DynamicKn));
            Add("StaticLoadRating_kN", Number(rating.StaticKn));
            Add("ReferenceSpeed_rpm", Number(rating.ReferenceRpm));
            Add("LimitingSpeed_rpm", Number(rating.LimitingRpm));
            Add("CatalogueMass_kg", Number(rating.MassKg));
        }

        return new BearingEvaluation
        {
            Problems = problems,
            Deviations = deviations,
            Supplier = supplier.Id,
            Type = type,
            Designation = designation,
            Standard = type.Standard,
            FileStem = stem,
            Description = description,
            Material = material,
            IsCustom = custom,
            Bore = bore,
            Outside = outside,
            Width = width,
            CornerRadius = radius,
            Dimensions = dimensions,
            Properties = properties,
            Rating = custom ? null : rating,
        };

        void Add(string name, string? value)
        {
            if (value is not null)
            {
                properties[name] = value;
            }
        }
    }

    private static string? Number(double? value) => value?.ToString("0.#####", CultureInfo.InvariantCulture);

    private static string Short(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Fixed(double value) => value.ToString("0.0##", CultureInfo.InvariantCulture);
}
