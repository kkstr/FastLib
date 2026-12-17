using System.Globalization;
using FastenerStudio.Core.Fasteners;

namespace FastenerStudio.Core.Misc;

/// <param name="TypeId">A <see cref="MiscType.Id"/>.</param>
/// <param name="Size">A <see cref="MiscSize.Key"/>.</param>
/// <param name="Dimensions">Changed values only: they make the part custom.</param>
/// <param name="Material">A <see cref="MiscMaterial.Id"/>; null = the type's first.</param>
public sealed record MiscRequest(string TypeId, string Size, IReadOnlyDictionary<string, double>? Dimensions = null,
    string? Material = null);

/// <summary>Everything about one circlip, O-ring or seal: what to show, what to build, what to write into the part.</summary>
public sealed record MiscEvaluation
{
    public IReadOnlyList<string> Problems { get; init; } = [];
    public bool IsValid => Problems.Count == 0;

    /// <summary>Where the part departs from the standard; never blocks a build.</summary>
    public IReadOnlyList<string> Deviations { get; init; } = [];
    public MiscType? Type { get; init; }
    public MiscSize? Size { get; init; }
    public string Designation { get; init; } = "";
    public string Standard { get; init; } = "";
    public string FileStem { get; init; } = "";
    public string Description { get; init; } = "";

    /// <summary>The SOLIDWORKS library material.</summary>
    public string Material { get; init; } = "";

    /// <summary>What the material is called (NBR, spring steel): drawn on the sheet.</summary>
    public string MaterialLabel { get; init; } = "";
    public bool IsCustom { get; init; }

    /// <summary>The dimensions that shape the part, as built.</summary>
    public IReadOnlyList<DimensionValue> Dimensions { get; init; } = [];

    /// <summary>Fixed by the standard and shown only: the groove of a circlip.</summary>
    public IReadOnlyList<DimensionValue> Groove { get; init; } = [];
    public IReadOnlyDictionary<string, string> Properties { get; init; } = new Dictionary<string, string>();

    public double this[string key] => Dimensions.Concat(Groove).First(d => d.Key == key).Value;
}

/// <summary>Validation, naming and properties for the Misc tab.</summary>
public static class MiscEvaluator
{
    public static MiscEvaluation Evaluate(MiscRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        static MiscEvaluation Fail(string problem) => new() { Problems = [problem] };

        if (MiscData.Find(request.TypeId) is not { } type)
        {
            return Fail($"Unknown type '{request.TypeId}'.");
        }

        if (type.Find(request.Size) is not { } size)
        {
            return Fail($"There is no size '{request.Size}' in {type.Standard}.");
        }

        // One of the part's own materials, or else the CAD library name of any other
        var asked = request.Material?.Trim();
        if (asked?.Length > MaterialNames.Longest)
        {
            return Fail("That material name is too long.");
        }

        var material = string.IsNullOrEmpty(asked) ? type.Materials[0]
            : type.Materials.FirstOrDefault(m => m.Id == asked || m.CadName.Equals(asked, StringComparison.OrdinalIgnoreCase))
            ?? new MiscMaterial(MaterialNames.Tag(asked), asked, asked);
        var shortName = type.Materials.Contains(material) ? material.Label.Split(' ')[0] : material.Label;

        double Given(string key) => request.Dimensions?.TryGetValue(key, out var v) == true ? v : size[key];
        DimensionValue Dimension(string key, string label) => new(key, label, Given(key), size[key], Applies: true);
        DimensionValue Fixed(string key, string label) => new(key, label, size[key], size[key], Applies: true);

        var circlip = type.Kind is MiscKind.ShaftCirclip or MiscKind.BoreCirclip;
        List<DimensionValue> dimensions = type.Kind switch
        {
            MiscKind.ShaftCirclip or MiscKind.BoreCirclip =>
            [
                Dimension("s", "Thickness s"),
                Dimension("d3", "Free diameter d3"),
                Dimension("a", "Lug height a"),
                Dimension("b", "Radial width b"),
                Dimension("d5", "Hole diameter d5"),
            ],
            MiscKind.ORing => [Dimension("d1", "Inside diameter d1"), Dimension("d2", "Cross-section d2")],
            _ => [Dimension("d1", "Shaft d1"), Dimension("D", "Bore D"), Dimension("b", "Width b")],
        };
        List<DimensionValue> groove = circlip
            ?
            [
                Fixed("d1", type.Kind == MiscKind.ShaftCirclip ? "Shaft d1" : "Bore d1"),
                Fixed("d2", "Groove diameter d2"),
                Fixed("m", "Groove width m"),
                Fixed("n", "Edge margin n min"),
            ]
            : [];
        double V(string key) => dimensions.First(d => d.Key == key).Value;

        var problems = new List<string>();
        if (dimensions.Any(d => !double.IsFinite(d.Value)))
        {
            problems.Add("A dimension is not a number.");
        }
        else if (dimensions.Any(d => d.Value <= 0))
        {
            problems.Add("Every dimension must be over 0.");
        }
        else
        {
            problems.AddRange(type.Kind switch
            {
                MiscKind.ShaftCirclip or MiscKind.BoreCirclip => CirclipProblems(type.Kind, V("d3"), V("a"), V("b"), V("d5")),
                MiscKind.ORing => [],
                _ => SealProblems(V("d1"), V("D"), V("b")),
            });
        }

        if (problems.Count == 0 && circlip
            && MiscRecipe.CirclipShape(type.Kind == MiscKind.ShaftCirclip, V("d3"), V("a"), V("b"), V("d5"), V("s")) is null)
        {
            problems.Add("The lugs don't fit the ring: check a, b, d3 and d5.");
        }

        var custom = dimensions.Any(d => Math.Abs(d.Value - d.StandardValue) > 0.0005);
        var sizeText = type.Kind switch
        {
            MiscKind.ShaftCirclip or MiscKind.BoreCirclip => $"{N(size["d1"])}x{N(V("s"))}",
            MiscKind.ORing => $"{size.Key}A-{F2(V("d1"))}x{F2(V("d2"))}",
            _ => $"{N(V("d1"))}x{N(V("D"))}x{N(V("b"))}",
        };
        var designation = type.Kind switch
        {
            MiscKind.ShaftCirclip or MiscKind.BoreCirclip => $"{type.Standard} - {N(size["d1"])} x {N(V("s"))}",
            MiscKind.ORing => $"O-ring ISO 3601-1 - {size.Key}A - {F2(V("d1"))} x {F2(V("d2"))} - N",
            _ => $"DIN 3760 - A {N(V("d1"))} x {N(V("D"))} x {N(V("b"))} - {shortName}",
        };
        var materialTag = material == type.Materials[0] && circlip ? "" : "_" + material.Id.ToUpperInvariant();
        var stem = type.Standard.Replace(" ", "", StringComparison.Ordinal) + "_" + sizeText + materialTag
            + (type.Kind == MiscKind.ShaftSeal ? "_SIMPLE" : "") + (custom ? "_CUSTOM" : "");
        var description = type.Kind switch
        {
            MiscKind.ShaftCirclip => $"CIRCLIP FOR SHAFT {N(size["d1"])}x{N(V("s"))}",
            MiscKind.BoreCirclip => $"CIRCLIP FOR BORE {N(size["d1"])}x{N(V("s"))}",
            MiscKind.ORing => $"O-RING {F2(V("d1"))}x{F2(V("d2"))} {shortName}",
            _ => $"SHAFT SEAL {N(V("d1"))}x{N(V("D"))}x{N(V("b"))} {shortName} (SIMPLIFIED)",
        } + (custom ? " (CUSTOM)" : "");

        List<string> deviations =
        [
            .. dimensions.Where(d => Math.Abs(d.Value - d.StandardValue) > 0.0005)
                .Select(d => $"{d.Label}: {N(d.Value)}, standard is {N(d.StandardValue)}."),
        ];
        if (material != type.Materials[0])
        {
            deviations.Add($"Material is {material.Label}; {type.Standard} parts are normally {type.Materials[0].Label}.");
        }

        var properties = new Dictionary<string, string>
        {
            ["Description"] = description,
            ["Standard"] = custom ? $"Custom (based on {type.Standard})" : type.Standard,
            ["Designation"] = designation,
            ["Type"] = type.Label,
        };
        foreach (var d in dimensions.Concat(groove))
        {
            properties[d.Label] = d.Value.ToString("0.0##", CultureInfo.InvariantCulture);
        }

        if (circlip && !custom)
        {
            properties["Mass per 1000 (kg)"] = size["mass"].ToString("0.###", CultureInfo.InvariantCulture);
        }

        properties["Material grade"] = material.Label;
        if (type.Kind == MiscKind.ShaftSeal)
        {
            properties["Model"] = "Simplified section (no spring or metal insert)";
        }

        properties["PartNo"] = stem;

        return new MiscEvaluation
        {
            Problems = problems,
            Deviations = deviations,
            Type = type,
            Size = size,
            Designation = designation,
            Standard = type.Standard,
            FileStem = stem,
            Description = description,
            Material = material.CadName,
            MaterialLabel = material.Label,
            IsCustom = custom,
            Dimensions = dimensions,
            Groove = groove,
            Properties = properties,
        };
    }

    private static List<string> CirclipProblems(MiscKind kind, double d3, double a, double b, double d5)
    {
        var problems = new List<string>();
        if (b >= a)
        {
            problems.Add("The lugs (a) must stand higher than the ring is wide (b).");
        }

        if (d5 >= a * 0.8)
        {
            problems.Add("The hole (d5) is too big for the lug height (a).");
        }

        if (kind == MiscKind.BoreCirclip && a >= d3 / 2 * 0.9)
        {
            problems.Add("The lugs would meet in the middle: a is too big for d3.");
        }

        return problems;
    }

    private static List<string> SealProblems(double d1, double outside, double b)
    {
        var problems = new List<string>();
        if ((outside - d1) / 2 < 2.5)
        {
            problems.Add("The bore D must be at least 5 mm over the shaft d1.");
        }

        if (b < 2)
        {
            problems.Add("The width b must be at least 2 mm.");
        }

        return problems;
    }

    internal static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static string F2(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
}
