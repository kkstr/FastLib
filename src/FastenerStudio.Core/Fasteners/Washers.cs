using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Fasteners;

/// <summary>
/// Rules for plain washers, ported from FastenerGenerator.bas (GetSpec, ValidateSpec, IsCustom, naming).
/// </summary>
public static class Washers
{
    public const double ChamferAngleDeg = 30;

    public static FastenerEvaluation Evaluate(FastenerRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var type = FastenerTypes.Find(request.TypeId);
        if (type is not { IsWasher: true })
        {
            return Invalid($"'{request.TypeId}' is not a washer type.");
        }

        var size = FastenerTypes.SizesFor(type).FirstOrDefault(s => s.Label.Equals(request.Size?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (size is null)
        {
            return Invalid($"Size '{request.Size}' isn't available for {type.CoarseStandard}.");
        }

        var std = FastenerTypes.Washer(type, size)!;
        var dims = request.Dimensions ?? new Dictionary<string, double>();
        double? Override(string key) => dims.TryGetValue(key, out var v) && double.IsFinite(v) && v > 0 ? v : null;

        var grade = request.Grade is { } g && type.Grades.Contains(g) ? g : type.DefaultGrade;
        var material = string.IsNullOrWhiteSpace(request.Material) ? FastenerTypes.MaterialForGrade(grade) : request.Material.Trim();
        var spec = new WasherSpec(type, size,
            Override(DimensionKeys.InsideDiameter) ?? std.InsideDiameter,
            Override(DimensionKeys.OutsideDiameter) ?? std.OutsideDiameter,
            Override(DimensionKeys.WasherThickness) ?? std.Thickness,
            grade, material);

        var isCustom = Differs(spec.InsideDiameter, std.InsideDiameter) || Differs(spec.OutsideDiameter, std.OutsideDiameter)
            || Differs(spec.Thickness, std.Thickness);
        var standard = type.CoarseStandard;
        var fileStem = standard.Replace(" ", "", StringComparison.Ordinal)
            + $"_{size.Label}_{grade.Replace(" ", "", StringComparison.Ordinal)}" + (isCustom ? "_CUSTOM" : "");
        var description = $"{type.DescriptionName} {size.Label} - {grade}" + (isCustom ? " (CUSTOM)" : "");

        var dimensions = new List<DimensionValue>
        {
            new(DimensionKeys.InsideDiameter, "Inside diameter d1 (mm)", spec.InsideDiameter, std.InsideDiameter, true),
            new(DimensionKeys.OutsideDiameter, "Outside diameter d2 (mm)", spec.OutsideDiameter, std.OutsideDiameter, true),
            new(DimensionKeys.WasherThickness, "Thickness h (mm)", spec.Thickness, std.Thickness, true),
        };

        var properties = new Dictionary<string, string>
        {
            ["Description"] = description,
            ["Standard"] = isCustom ? $"Custom (based on {standard})" : standard,
            ["Size"] = size.Label,
            ["Grade"] = grade,
            ["PartNo"] = fileStem,
        };

        return new FastenerEvaluation(Validate(spec), null, standard, fileStem, description, isCustom, dimensions, properties, spec);
    }

    public static IReadOnlyList<string> Validate(WasherSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var problems = new List<string>();
        if (spec.OutsideDiameter <= spec.InsideDiameter)
        {
            problems.Add("Outside diameter must be larger than the inside.");
        }
        else if (spec.Chamfered && (spec.OutsideDiameter / 2) - ChamferWidth(spec) <= spec.InsideDiameter / 2)
        {
            problems.Add("The chamfer would reach the hole: the washer is too thick for its width.");
        }

        return problems;
    }

    /// <summary>Radial width of the ISO 7090 chamfer: half the thickness deep at 30 degrees from the face.</summary>
    public static double ChamferWidth(WasherSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec.Thickness / 2 / Math.Tan(ChamferAngleDeg * Math.PI / 180);
    }

    private static bool Differs(double a, double b) => Math.Abs(a - b) > 0.0005;

    private static FastenerEvaluation Invalid(string problem) =>
        new([problem], null, "", "", "", false, [], new Dictionary<string, string>(), null);
}
