namespace FastenerStudio.Core.Fasteners;

/// <summary>Everything resolved for one hex head screw or bolt (mm).</summary>
public sealed record HexFastenerSpec(
    FastenerType Type,
    MetricSize Size,
    double Pitch,
    double Length,
    double AcrossFlats,
    double HeadHeight,
    double ThreadLength,
    double TipChamfer,
    double ChamferFaceFactor,
    double ChamferAngleDeg,
    string Grade,
    string Material,
    ThreadMode ThreadMode,
    bool LeftHand,
    bool TipChamferOn,
    bool HeadChamferOn,
    double FlangeDiameter = 0,
    double FlangeThickness = 0)
{
    public double D => Size.D;

    public bool HasFlange => FlangeDiameter > 0;

    public bool IsCoarse => Math.Abs(Pitch - Size.CoarsePitch) < 1e-9;

    public bool IsPartiallyThreaded => ThreadLength < Length - 0.01;
}

/// <param name="Key">Dimension key.</param>
/// <param name="Label">UI label.</param>
/// <param name="Value">Value in use.</param>
/// <param name="StandardValue">Value from the standard / automatic rule.</param>
/// <param name="Applies">False when an option is off (e.g. tip chamfer size with no tip chamfer).</param>
public sealed record DimensionValue(string Key, string Label, double Value, double StandardValue, bool Applies);

/// <summary>A too-short partially threaded bolt: build the fully threaded screw instead?</summary>
public sealed record TypeSuggestion(string TypeId, string Message);

/// <summary>Result of checking a request: problems (empty = buildable), names, properties, resolved spec.</summary>
public sealed record FastenerEvaluation(
    IReadOnlyList<string> Problems,
    TypeSuggestion? Suggestion,
    string Standard,
    string FileStem,
    string Description,
    bool IsCustom,
    IReadOnlyList<DimensionValue> Dimensions,
    IReadOnlyDictionary<string, string> Properties,
    HexFastenerSpec? Spec)
{
    public bool IsValid => Problems.Count == 0 && Spec is not null;
}

public enum PitchKind
{
    Coarse,
    Fine,
    NonStandard,
}

public sealed record PitchOption(double Value, PitchKind Kind, string Label);

/// <summary>Choices for a type and size, for the menus.</summary>
public sealed record SizeOptions(IReadOnlyList<PitchOption> Pitches, IReadOnlyList<double> Lengths, double DefaultLength);
