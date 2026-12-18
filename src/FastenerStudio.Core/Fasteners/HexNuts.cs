namespace FastenerStudio.Core.Fasteners;

/// <summary>
/// Rules for hex nuts (ISO 4032 / 4035 / 4033 / 4034, fine 8673 / 8675 / 8674) and the ISO 4161 flange
/// nut, ported from FastenerGenerator.bas (GetSpec, ValidateSpec, IsCustom, CountersinkDepth, naming).
/// </summary>
public static class HexNuts
{
    public static FastenerEvaluation Evaluate(FastenerRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var type = FastenerTypes.Find(request.TypeId);
        if (type is not { IsNut: true })
        {
            return Invalid($"'{request.TypeId}' is not a nut type.");
        }

        var size = FastenerTypes.SizesFor(type).FirstOrDefault(s => s.Label.Equals(request.Size?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (size is null)
        {
            return Invalid($"Size '{request.Size}' isn't available for {type.CoarseStandard}.");
        }

        var std = FastenerTypes.Nut(type, size)!;
        var dims = request.Dimensions ?? new Dictionary<string, double>();
        double? Override(string key) => dims.TryGetValue(key, out var v) && double.IsFinite(v) && v > 0 ? v : null;

        var pitch = request.Pitch is > 0 ? request.Pitch.Value : size.CoarsePitch;
        var grade = request.Grade is { } g && type.Grades.Contains(g) ? g : type.DefaultGrade;
        var material = string.IsNullOrWhiteSpace(request.Material) ? FastenerTypes.MaterialForGrade(grade) : request.Material.Trim();
        var washerFace = request.WasherFace && type.WasherFaceOffered;

        var s = Override(DimensionKeys.AcrossFlats) ?? std.AcrossFlats;
        var m = Override(DimensionKeys.NutHeight) ?? std.Height;
        var dw = type.WasherFaceOffered ? Override(DimensionKeys.WasherFaceDiameter) ?? std.WasherFaceDiameter : 0;
        var dc = std.FlangeDiameter > 0 ? Override(DimensionKeys.FlangeDiameter) ?? std.FlangeDiameter : 0;
        var c = std.FlangeThickness > 0 ? Override(DimensionKeys.FlangeThickness) ?? std.FlangeThickness : 0;
        var factor = Override(DimensionKeys.HexChamferFaceFactor) ?? HexFasteners.DefaultChamferFaceFactor;
        var angle = Override(DimensionKeys.HexChamferAngle) ?? HexFasteners.DefaultChamferAngleDeg;

        var hN = std.OverallHeight > 0 ? Override(DimensionKeys.OverallHeight) ?? std.OverallHeight : 0;

        var spec = new NutSpec(type, size, pitch, s, m, dw, dc, c, factor, angle, grade, material,
            request.ThreadMode, request.LeftHand, request.NutChamfer, request.NutCountersink, washerFace, hN);

        // As in the macro, dw only counts toward CUSTOM where a washer face is offered.
        var isCustom = !HexFasteners.IsStandardPitch(type, size, pitch)
            || Differs(s, std.AcrossFlats) || Differs(m, std.Height) || Differs(dw, std.WasherFaceDiameter)
            || Differs(dc, std.FlangeDiameter) || Differs(c, std.FlangeThickness) || Differs(hN, std.OverallHeight)
            || Differs(factor, HexFasteners.DefaultChamferFaceFactor) || Differs(angle, HexFasteners.DefaultChamferAngleDeg);

        var problems = Validate(spec);
        var standard = HexFasteners.StandardName(spec);
        var fileStem = FileStem(spec, isCustom);
        var description = $"{type.DescriptionName} {HexFasteners.ThreadCallout(spec)} - {grade} - {HexFasteners.StandardName(spec)}" + (isCustom ? " (CUSTOM)" : "");

        var dimensions = new List<DimensionValue>
        {
            new(DimensionKeys.AcrossFlats, "Nut across flats s (mm)", s, std.AcrossFlats, true),
            new(DimensionKeys.NutHeight, hN > 0 ? "Hex height m (mm)" : "Nut height m (mm)", m, std.Height, true),
        };
        if (std.OverallHeight > 0)
        {
            dimensions.Add(new(DimensionKeys.OverallHeight, "Overall height h (mm)", hN, std.OverallHeight, true));
        }

        if (type.WasherFaceOffered)
        {
            dimensions.Add(new(DimensionKeys.WasherFaceDiameter, "Washer face dia dw (mm)", dw, std.WasherFaceDiameter, washerFace));
        }

        if (std.FlangeDiameter > 0)
        {
            dimensions.Add(new(DimensionKeys.FlangeDiameter, "Flange diameter dc (mm)", dc, std.FlangeDiameter, true));
            dimensions.Add(new(DimensionKeys.FlangeThickness, "Flange thickness c (mm)", c, std.FlangeThickness, true));
        }

        dimensions.Add(new(DimensionKeys.HexChamferFaceFactor, "Hex chamfer face dia / s", factor, HexFasteners.DefaultChamferFaceFactor, request.NutChamfer));
        dimensions.Add(new(DimensionKeys.HexChamferAngle, "Hex chamfer angle (deg)", angle, HexFasteners.DefaultChamferAngleDeg, request.NutChamfer));

        var properties = new Dictionary<string, string>
        {
            ["Description"] = description,
            ["Standard"] = isCustom ? $"Custom (based on {standard})" : standard,
            ["Size"] = size.Label,
            ["Grade"] = grade,
            ["Pitch"] = HexFasteners.Fmt(pitch),
            ["Thread"] = HexFasteners.ThreadCallout(spec),
            ["ThreadType"] = request.ThreadMode.ToString(),
            ["PartNo"] = fileStem,
        };

        return new FastenerEvaluation(problems, null, standard, fileStem, description, isCustom, dimensions, properties, spec);
    }

    public static IReadOnlyList<string> Validate(NutSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var problems = new List<string>();
        var d = spec.D;
        if (!double.IsFinite(spec.Pitch) || spec.Pitch <= 0 || spec.Pitch >= d / 2)
        {
            problems.Add($"Pitch {HexFasteners.Fmt(spec.Pitch)} doesn't suit {spec.Size.Label}.");
        }

        if (spec.AcrossFlats <= d * 1.2)
        {
            problems.Add("Nut across flats is too small for the thread.");
        }

        if (spec.Height <= 2 * spec.Pitch)
        {
            problems.Add("Nut height is too small for the pitch.");
        }

        if (spec.HasFlange)
        {
            if (spec.FlangeDiameter <= spec.AcrossFlats)
            {
                problems.Add("Flange diameter must be larger than the across flats.");
            }

            if (spec.FlangeThickness >= spec.Height / 2)
            {
                problems.Add("Flange thickness must be less than half the nut height.");
            }
        }

        if (spec.HasInsert)
        {
            if (spec.OverallHeight <= spec.Height + 0.5)
            {
                problems.Add("Overall height must be more than the hex height.");
            }

            if (spec.CollarRadius <= spec.CounterboreRadius + 0.3)
            {
                problems.Add("Across flats is too small for the nylon collar.");
            }

            if (spec.ChamferOn && (spec.ChamferFaceFactor * spec.AcrossFlats / 2) - 0.2 <= spec.CollarRadius)
            {
                problems.Add("Hex chamfer would cut into the nylon collar.");
            }
        }

        if (spec.WasherFaceOn && (spec.WasherFaceDiameter <= d * 1.1 || spec.WasherFaceDiameter >= spec.AcrossFlats))
        {
            problems.Add("Washer face diameter must be between 1.1 d and s.");
        }

        if (spec.ChamferOn)
        {
            if (spec.ChamferFaceFactor * spec.AcrossFlats / 2 <= d / 2)
            {
                problems.Add("Hex chamfer face diameter is smaller than the thread.");
            }

            if (spec.ChamferFaceFactor >= 2 / Math.Sqrt(3))
            {
                problems.Add("Hex chamfer face is past the hex corners (factor must be under 1.15).");
            }

            if (spec.ChamferAngleDeg <= 0 || spec.ChamferAngleDeg >= 90)
            {
                problems.Add("Hex chamfer angle must be between 0 and 90 deg.");
            }
            else if (ChamferedSides(spec) * CornerChamferDepth(spec) >= spec.Height)
            {
                problems.Add("Hex chamfers would cut the nut corners away completely: reduce the angle or raise the face factor.");
            }
        }

        return problems;
    }

    /// <summary>Countersink depth: 120° cone from D1 out to 1.05 d at the face (ISO: d to 1.08 d).</summary>
    public static double CountersinkDepth(NutSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return ((1.05 * spec.D) - spec.BoreDiameter) / 2 / Math.Tan(60 * Math.PI / 180);
    }

    /// <summary>Washer face height (macro: 0.4 up to M6, 0.6 up to M16, else 0.8).</summary>
    public static double WasherFaceHeight(double d) => d <= 6 ? 0.4 : d <= 16 ? 0.6 : 0.8;

    /// <summary>Top always; bearing side too unless it has a flange or a washer face.</summary>
    public static int ChamferedSides(NutSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec.HasFlange || spec.WasherFaceOn ? 1 : 2;
    }

    public static double CornerChamferDepth(NutSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var r0 = spec.ChamferFaceFactor * spec.AcrossFlats / 2;
        return ((spec.AcrossFlats / Math.Sqrt(3)) - r0) * Math.Tan(spec.ChamferAngleDeg * Math.PI / 180);
    }

    /// <summary>e.g. "NT_M10x1.5_8_H": pitch always shown, no length.</summary>
    public static string FileStem(NutSpec spec, bool isCustom)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec.Type.Prefix
            + $"_{spec.Size.Label}x{HexFasteners.Fmt(spec.Pitch)}_{spec.Grade.Replace(" ", "", StringComparison.Ordinal)}"
            + spec.Type.TagSuffix
            + (spec.LeftHand ? "_LH" : "")
            + (isCustom ? "_CUSTOM" : "");
    }

    private static bool Differs(double a, double b) => Math.Abs(a - b) > 0.0005;

    private static FastenerEvaluation Invalid(string problem) =>
        new([problem], null, "", "", "", false, [], new Dictionary<string, string>(), null);
}
