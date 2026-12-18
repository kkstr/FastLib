using System.Globalization;

namespace FastenerStudio.Core.Fasteners;

/// <summary>
/// Rules for hex head screws and bolts, ported from FastenerGenerator.bas (GetSpec, ThreadLength,
/// BoltThreadB, TipChamfer, ValidateSpec, IsCustom, StandardName, Description, FileStem, ApplyProperties).
/// </summary>
public static class HexFasteners
{
    public const double DefaultChamferFaceFactor = 0.95;
    public const double DefaultChamferAngleDeg = 30;
    private const double DiffersTolerance = 0.0005;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---------------------------------------------------------------- menus

    public static SizeOptions? Options(string typeId, string sizeLabel)
    {
        var type = FastenerTypes.Find(typeId);
        var size = type is null ? null : FastenerTypes.SizesFor(type).FirstOrDefault(s => s.Label.Equals(sizeLabel, StringComparison.OrdinalIgnoreCase));
        if (type is null || size is null)
        {
            return null;
        }

        return new SizeOptions(Pitches(type, size), Lengths(type, size), DefaultLength(type, size));
    }

    /// <summary>One step coarser (non-standard), coarse, the standard fine pitches, one step finer (non-standard).</summary>
    public static IReadOnlyList<PitchOption> Pitches(FastenerType type, MetricSize size)
    {
        var list = new List<PitchOption>();
        if (MetricData.PitchStep(size.CoarsePitch, -1) is { } coarser && coarser < size.D / 2)
        {
            list.Add(new(coarser, PitchKind.NonStandard, $"{Fmt(coarser)} (non-standard)"));
        }

        list.Add(new(size.CoarsePitch, PitchKind.Coarse, $"{Fmt(size.CoarsePitch)} (coarse)"));
        var finest = size.CoarsePitch;
        if (type.FineStandard is not null)
        {
            foreach (var fine in MetricData.FinePitches(size.Label))
            {
                list.Add(new(fine, PitchKind.Fine, $"{Fmt(fine)} (fine)"));
                finest = Math.Min(finest, fine);
            }
        }

        if (MetricData.PitchStep(finest, 1) is { } finer)
        {
            list.Add(new(finer, PitchKind.NonStandard, $"{Fmt(finer)} (non-standard)"));
        }

        return list;
    }

    public static double MinLength(FastenerType type, MetricSize size) =>
        Math.Max(3, type.Family switch
        {
            FastenerFamily.Countersunk => 1.5 * size.D,
            FastenerFamily.ButtonHead => 1.25 * size.D,
            FastenerFamily.SetScrew => size.D,
            _ => type.PartiallyThreaded ? (3.5 * size.D) + 6 : 2 * size.D,
        });

    public static double MaxLength(FastenerType type, MetricSize size) =>
        Math.Min(300, size.D * type.Family switch
        {
            FastenerFamily.Countersunk => 8,
            FastenerFamily.ButtonHead or FastenerFamily.SetScrew => 5,
            _ => 10,
        });

    public static IReadOnlyList<double> Lengths(FastenerType type, MetricSize size) =>
        [.. MetricData.StandardLengths.Where(l => l >= MinLength(type, size) && l <= MaxLength(type, size))];

    public static double DefaultLength(FastenerType type, MetricSize size)
    {
        var target = size.D * type.Family switch
        {
            FastenerFamily.SetScrew => 2,
            FastenerFamily.Countersunk or FastenerFamily.ButtonHead => 2.5,
            _ => 4,
        };
        var lengths = Lengths(type, size);
        return lengths.Count == 0 ? target : lengths.MinBy(l => Math.Abs(l - target));
    }

    // ---------------------------------------------------------------- rules

    /// <summary>ISO 4014 / 4016 thread length b: 2d+6 (L ≤ 125), 2d+12 (L ≤ 200), 2d+25.</summary>
    public static double BoltThreadB(double d, double length) =>
        length <= 125 ? (2 * d) + 6 : length <= 200 ? (2 * d) + 12 : (2 * d) + 25;

    /// <summary>Thread length from the tip per standard, clamped to [pitch, shank length]: bolts have the
    /// ISO 4014 length b, ISO 4762 / 10642 have 2d+12 (reference), everything else is threaded to the head.</summary>
    public static double AutoThreadLength(FastenerType type, double d, double pitch, double shankLength) =>
        ClampThread(
            type.PartiallyThreaded ? BoltThreadB(d, shankLength)
                : type.Family is FastenerFamily.SocketHead or FastenerFamily.Countersunk ? (2 * d) + 12
                : shankLength,
            pitch, shankLength);

    /// <summary>45° tip chamfer (radial, mm): 1.25 × thread depth + 0.05 d, rounded to 0.05. M8 = 1.35.</summary>
    public static double AutoTipChamfer(double d, double pitch)
    {
        var c = (1.25 * (d - MetricData.ExternalMinorDiameter(d, pitch)) / 2) + (0.05 * d);
        return Math.Round(c * 20, MidpointRounding.ToEven) / 20; // VBA Round is banker's rounding
    }

    /// <summary>Runout cut depth where a partial thread ends: the root climbs out of the major diameter.</summary>
    public static double RunoutDepth(double d, double pitch)
    {
        var rRoot = 0.95 * MetricData.ExternalMinorDiameter(d, pitch) / 2;
        return Math.Sqrt(Math.Pow(d / 2, 2) - Math.Pow(rRoot, 2)) + 0.2;
    }

    public static bool IsStandardPitch(FastenerType type, MetricSize size, double pitch) =>
        Math.Abs(pitch - size.CoarsePitch) < 1e-6
        || (type.FineStandard is not null && MetricData.FinePitches(size.Label).Any(p => Math.Abs(p - pitch) < 1e-6));

    // ---------------------------------------------------------------- evaluate

    public static FastenerEvaluation Evaluate(FastenerRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var type = FastenerTypes.Find(request.TypeId);
        if (type is not { Family: FastenerFamily.HexHead or FastenerFamily.HexFlange })
        {
            return Invalid($"Unknown screw or bolt type '{request.TypeId}'.");
        }

        var size = FastenerTypes.SizesFor(type).FirstOrDefault(s => s.Label.Equals(request.Size?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (size is null)
        {
            return Invalid($"Size '{request.Size}' isn't available for {type.CoarseStandard}.");
        }

        var dims = request.Dimensions ?? new Dictionary<string, double>();
        double? Override(string key) => dims.TryGetValue(key, out var v) && double.IsFinite(v) && v > 0 ? v : null;

        var pitch = request.Pitch is > 0 ? request.Pitch.Value : size.CoarsePitch;
        var length = request.Length ?? DefaultLength(type, size);
        var grade = request.Grade is { } g && type.Grades.Contains(g) ? g : type.DefaultGrade;
        var material = string.IsNullOrWhiteSpace(request.Material) ? FastenerTypes.MaterialForGrade(grade) : request.Material.Trim();

        var head = FastenerTypes.Head(type, size)!;
        var isFlange = type.Family == FastenerFamily.HexFlange;
        var s = Override(DimensionKeys.AcrossFlats) ?? head.AcrossFlats;
        var k = Override(DimensionKeys.HeadHeight) ?? head.HeadHeight;
        var dc = isFlange ? Override(DimensionKeys.FlangeDiameter) ?? head.FlangeDiameter : 0;
        var c = isFlange ? Override(DimensionKeys.FlangeThickness) ?? head.FlangeThickness : 0;
        var faceFactor = Override(DimensionKeys.HexChamferFaceFactor) ?? DefaultChamferFaceFactor;
        var angle = Override(DimensionKeys.HexChamferAngle) ?? DefaultChamferAngleDeg;

        var autoThread = AutoThreadLength(type, size.D, pitch, length);
        var threadOverride = Override(DimensionKeys.ThreadLength) is { } t && Math.Abs(t - autoThread) > 1e-4 ? t : (double?)null;
        var threadLength = threadOverride is { } tl ? ClampThread(tl, pitch, length) : autoThread;

        var autoTip = AutoTipChamfer(size.D, pitch);
        var tipOverride = Override(DimensionKeys.TipChamfer) is { } tc && Math.Abs(tc - autoTip) > 1e-4 ? tc : (double?)null;
        var tip = tipOverride ?? autoTip;

        var spec = new HexFastenerSpec(type, size, pitch, length, s, k, threadLength, tip, faceFactor, angle, grade, material,
            request.ThreadMode, request.LeftHand, request.TipChamfer, request.HeadChamfer, dc, c);

        var isCustom = !IsStandardPitch(type, size, pitch)
            || Differs(s, head.AcrossFlats) || Differs(k, head.HeadHeight)
            || Differs(dc, head.FlangeDiameter) || Differs(c, head.FlangeThickness)
            || threadOverride is not null || tipOverride is not null
            || Differs(faceFactor, DefaultChamferFaceFactor) || Differs(angle, DefaultChamferAngleDeg);

        var problems = Validate(spec);
        TypeSuggestion? suggestion = null;
        if (problems.Count == 0 && type.FullyThreadedAlternativeId is not null && threadOverride is null
            && length < BoltThreadB(size.D, length) + (2 * pitch))
        {
            var alternative = FastenerTypes.Find(type.FullyThreadedAlternativeId!)!;
            var b = BoltThreadB(size.D, length);
            problems = [$"{size.Label} x {FmtLen(length)} is too short for a partially threaded {StandardName(spec)} bolt (thread length b = {FmtLen(b)} mm)."];
            suggestion = new TypeSuggestion(alternative.Id,
                $"Build it as a fully threaded {StandardName(spec with { Type = alternative })} screw instead?");
        }

        var standard = StandardName(spec);
        var fileStem = FileStem(spec, isCustom);
        var description = Description(spec, isCustom);
        var dimensions = new List<DimensionValue>
        {
            new(DimensionKeys.AcrossFlats, "Head across flats s (mm)", s, head.AcrossFlats, true),
            new(DimensionKeys.HeadHeight, "Head height k (mm)", k, head.HeadHeight, true),
        };
        if (isFlange)
        {
            dimensions.Add(new(DimensionKeys.FlangeDiameter, "Flange diameter dc (mm)", dc, head.FlangeDiameter, true));
            dimensions.Add(new(DimensionKeys.FlangeThickness, "Flange thickness c (mm)", c, head.FlangeThickness, true));
        }

        dimensions.AddRange(new DimensionValue[]
        {
            new(DimensionKeys.ThreadLength, "Thread length from tip (mm)", threadLength, autoThread, request.ThreadMode != ThreadMode.None),
            new(DimensionKeys.TipChamfer, "Tip chamfer, 45 deg (mm)", tip, autoTip, request.TipChamfer),
            new(DimensionKeys.HexChamferFaceFactor, "Hex chamfer face dia / s", faceFactor, DefaultChamferFaceFactor, request.HeadChamfer),
            new(DimensionKeys.HexChamferAngle, "Hex chamfer angle (deg)", angle, DefaultChamferAngleDeg, request.HeadChamfer),
        });

        var properties = Properties(spec, isCustom);

        return new FastenerEvaluation(problems, suggestion, standard, fileStem, description, isCustom, dimensions, properties, spec);
    }

    /// <summary>The custom properties of a screw or bolt, as the macro writes them.</summary>
    internal static Dictionary<string, string> Properties(ILengthSpec spec, bool isCustom)
    {
        var standard = StandardName(spec);
        var properties = new Dictionary<string, string>
        {
            ["Description"] = Description(spec, isCustom),
            ["Standard"] = isCustom ? $"Custom (based on {standard})" : standard,
            ["Size"] = spec.Size.Label,
            ["Grade"] = spec.Grade,
            ["Pitch"] = Fmt(spec.Pitch),
            ["Thread"] = ThreadCallout(spec),
            ["ThreadType"] = spec.ThreadMode.ToString(),
            ["Length"] = FmtLen(spec.Length),
        };
        // The macro gives set screws no ThreadLength: they are threaded all over.
        if (spec is IScrewSpec screw && spec.ThreadMode != ThreadMode.None)
        {
            properties["ThreadLength"] = Fmt(screw.ThreadLength);
        }

        properties["PartNo"] = FileStem(spec, isCustom);
        return properties;
    }

    /// <summary>Problems any screw can have: length, pitch and tip chamfer.</summary>
    internal static List<string> ValidateShank(IScrewSpec spec)
    {
        var problems = new List<string>();
        if (!double.IsFinite(spec.Length) || spec.Length <= 0)
        {
            problems.Add("Enter a length.");
        }

        if (!double.IsFinite(spec.Pitch) || spec.Pitch <= 0 || spec.Pitch >= spec.Size.D / 2)
        {
            problems.Add($"Pitch {Fmt(spec.Pitch)} doesn't suit {spec.Size.Label}.");
        }

        if (spec.TipChamferOn && spec.TipChamfer >= spec.Size.D / 2)
        {
            problems.Add("Tip chamfer is too big for the diameter.");
        }

        // Not in the macro: the shank has to hold the tip chamfer and at least one turn of thread.
        var chamfer = spec.TipChamferOn ? spec.TipChamfer : 0;
        // (A countersunk screw shorter than its head has its own message.)
        var headOnly = spec is SocketScrewSpec { IsCountersunk: true } csk && csk.Length <= csk.HeadHeight + (2 * csk.Pitch);
        if (problems.Count == 0 && !headOnly && spec.ShankLength < chamfer + spec.Pitch - 1e-9)
        {
            var minimum = spec.Length - spec.ShankLength + chamfer + spec.Pitch;
            var parts = chamfer > 0 ? $"the {Fmt(chamfer)} mm tip chamfer and one pitch of thread" : "one pitch of thread";
            problems.Add($"Too short: {FmtLen(spec.Length)} mm can't take {parts}. At least {FmtLen(Math.Ceiling((minimum * 100) - 1e-6) / 100)} mm is needed.");
        }

        return problems;
    }

    /// <summary>All problems that stop a build (the macro reported only the first).</summary>
    public static IReadOnlyList<string> Validate(HexFastenerSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var problems = ValidateShank(spec);
        var d = spec.D;
        if (spec.AcrossFlats <= d)
        {
            problems.Add("Head across flats must be larger than the diameter.");
        }

        if (spec.HasFlange)
        {
            if (spec.FlangeDiameter <= spec.AcrossFlats)
            {
                problems.Add("Flange diameter must be larger than the across flats.");
            }

            if (spec.FlangeThickness >= spec.HeadHeight)
            {
                problems.Add("Flange thickness must be less than the head height.");
            }
        }

        if (spec.HeadChamferOn)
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
            else if (CornerChamferDepth(spec) >= spec.HeadHeight)
            {
                problems.Add("Hex chamfer would cut the head corners away completely: reduce the angle or raise the face factor.");
            }
            else if (spec.HasFlange && spec.HeadHeight - ChamferCutDepth(spec) <= spec.FlangeThickness)
            {
                problems.Add("Hex chamfer would cut into the flange: reduce the angle or the flange thickness.");
            }
        }

        return problems;
    }

    /// <summary>How far down the hex corners the head chamfer cone reaches.</summary>
    public static double CornerChamferDepth(HexFastenerSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var r0 = spec.ChamferFaceFactor * spec.AcrossFlats / 2;
        return ((spec.AcrossFlats / Math.Sqrt(3)) - r0) * Math.Tan(spec.ChamferAngleDeg * Math.PI / 180);
    }

    /// <summary>Full depth of the head chamfer cut (to its outer margin, as built by HexHeadRecipe.FaceChamfer).</summary>
    public static double ChamferCutDepth(HexFastenerSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var r0 = spec.ChamferFaceFactor * spec.AcrossFlats / 2;
        return ((spec.AcrossFlats / Math.Sqrt(3)) + 0.5 - r0) * Math.Tan(spec.ChamferAngleDeg * Math.PI / 180);
    }

    // ---------------------------------------------------------------- naming (keep identical to the macro)

    public static string StandardName(IFastenerSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return !spec.IsCoarse && spec.Type.FineStandard is not null ? spec.Type.FineStandard : spec.Type.CoarseStandard;
    }

    public static string ThreadCallout(IFastenerSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec.Size.Label + (spec.IsCoarse ? "" : "x" + Fmt(spec.Pitch)) + (spec.LeftHand ? " LH" : "");
    }

    public static string Description(ILengthSpec spec, bool isCustom)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return $"{spec.Type.DescriptionName} {ThreadCallout(spec)} x {FmtLen(spec.Length)} - {spec.Grade} - {StandardName(spec)}" + (isCustom ? " (CUSTOM)" : "");
    }

    /// <summary>e.g. "BT_M10x1.5x50_8.8_HB": the short code, not the standard; pitch always shown; a tag for the type at the end.</summary>
    public static string FileStem(ILengthSpec spec, bool isCustom)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec.Type.Prefix
            + $"_{spec.Size.Label}x{Fmt(spec.Pitch)}x{FmtLen(spec.Length)}_{spec.Grade.Replace(" ", "", StringComparison.Ordinal)}"
            + spec.Type.TagSuffix
            + (spec.LeftHand ? "_LH" : "")
            + (isCustom ? "_CUSTOM" : "");
    }

    /// <summary>VBA Format(x, "0.0##"): 1 -> "1.0", 1.25 -> "1.25".</summary>
    public static string Fmt(double x) => x.ToString("0.0##", Inv);

    /// <summary>VBA Format(x, "0.##") without a trailing dot: 50 -> "50", 12.5 -> "12.5".</summary>
    public static string FmtLen(double x) => x.ToString("0.##", Inv);

    internal static double ClampThread(double threadLength, double pitch, double length) =>
        Math.Max(Math.Min(threadLength, length), pitch);

    internal static bool Differs(double a, double b) => Math.Abs(a - b) > DiffersTolerance;

    internal static FastenerEvaluation Invalid(string problem) =>
        new([problem], null, "", "", "", false, [], new Dictionary<string, string>(), null);
}
