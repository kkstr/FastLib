namespace FastenerStudio.Core.Fasteners;

/// <summary>
/// Rules for parallel dowel pins, ISO 2338 and hardened ISO 8734, ported from FastenerGenerator.bas
/// (GetSpec, ValidateSpec, naming, properties). Sizes are plain diameters ("6"), not thread sizes.
/// </summary>
public static class Pins
{
    public const string Tolerance = "m6";

    public static FastenerEvaluation Evaluate(FastenerRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var type = FastenerTypes.Find(request.TypeId);
        if (type is not { IsPin: true })
        {
            return HexFasteners.Invalid($"Unknown dowel pin type '{request.TypeId}'.");
        }

        // The macro also accepts "M6" and "D6".
        var label = request.Size?.Trim().TrimStart('M', 'm', 'D', 'd');
        var size = FastenerTypes.SizesFor(type).FirstOrDefault(s => s.Label == label);
        if (size is null)
        {
            return HexFasteners.Invalid($"Size '{request.Size}' isn't available for {type.CoarseStandard}.");
        }

        var dims = request.Dimensions ?? new Dictionary<string, double>();
        var standardChamfer = MetricData.PinChamfer(size);
        var chamfer = dims.TryGetValue(DimensionKeys.PinChamfer, out var c) && double.IsFinite(c) && c > 0 ? c : standardChamfer;

        var length = request.Length ?? HexFasteners.DefaultLength(type, size);
        var grade = request.Grade is { } g && type.Grades.Contains(g) ? g : type.DefaultGrade;
        var material = string.IsNullOrWhiteSpace(request.Material) ? FastenerTypes.MaterialForGrade(grade) : request.Material.Trim();
        var spec = new PinSpec(type, size, length, chamfer, grade, material);

        var isCustom = HexFasteners.Differs(chamfer, standardChamfer);
        var standard = type.CoarseStandard;
        var fileStem = standard.Replace(" ", "", StringComparison.Ordinal)
            + $"_{size.Label}x{HexFasteners.FmtLen(length)}_{grade.Replace(" ", "", StringComparison.Ordinal)}" + (isCustom ? "_CUSTOM" : "");
        var description = $"{type.DescriptionName} {size.Label} x {HexFasteners.FmtLen(length)} - {grade}" + (isCustom ? " (CUSTOM)" : "");

        var dimensions = new List<DimensionValue>
        {
            new(DimensionKeys.PinChamfer, "End chamfer c (mm)", chamfer, standardChamfer, true),
        };

        var properties = new Dictionary<string, string>
        {
            ["Description"] = description,
            ["Standard"] = isCustom ? $"Custom (based on {standard})" : standard,
            ["Size"] = size.Label,
            ["Grade"] = grade,
            ["Length"] = HexFasteners.FmtLen(length),
            ["Tolerance"] = Tolerance,
            ["PartNo"] = fileStem,
        };

        return new FastenerEvaluation(Validate(spec), null, standard, fileStem, description, isCustom, dimensions, properties, spec);
    }

    /// <summary>All problems that stop a build.</summary>
    public static IReadOnlyList<string> Validate(PinSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (!double.IsFinite(spec.Length) || spec.Length <= 0)
        {
            return ["Enter a length."];
        }

        var problems = new List<string>();
        if (spec.Chamfer >= spec.D / 2)
        {
            problems.Add("End chamfer is too big for the diameter.");
        }

        if ((2 * spec.Chamfer) + 1 >= spec.Length)
        {
            problems.Add("Pin is too short for its end chamfers.");
        }

        return problems;
    }
}
