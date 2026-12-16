namespace FastenerStudio.Core.Fasteners;

/// <summary>What every resolved fastener has: naming and properties work from this.</summary>
public interface IFastenerSpec
{
    FastenerType Type { get; }

    MetricSize Size { get; }

    double Pitch { get; }

    string Grade { get; }

    string Material { get; }

    ThreadMode ThreadMode { get; }

    bool LeftHand { get; }

    bool IsCoarse => Math.Abs(Pitch - Size.CoarsePitch) < 1e-9;
}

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
    double FlangeThickness = 0) : IFastenerSpec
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

/// <summary>Everything resolved for one hex nut (mm). Bearing face at z = 0, nut to +Z.</summary>
public sealed record NutSpec(
    FastenerType Type,
    MetricSize Size,
    double Pitch,
    double AcrossFlats,
    double Height,
    double WasherFaceDiameter,
    double FlangeDiameter,
    double FlangeThickness,
    double ChamferFaceFactor,
    double ChamferAngleDeg,
    string Grade,
    string Material,
    ThreadMode ThreadMode,
    bool LeftHand,
    bool ChamferOn,
    bool CountersinkOn,
    bool WasherFaceOn) : IFastenerSpec
{
    public double D => Size.D;

    public bool HasFlange => FlangeDiameter > 0;

    /// <summary>ISO internal minor diameter D1: the bore.</summary>
    public double BoreDiameter => MetricData.InternalMinorDiameter(D, Pitch);
}

/// <summary>Everything resolved for one washer (mm). Plain face at z = 0, washer to +Z.</summary>
public sealed record WasherSpec(
    FastenerType Type,
    MetricSize Size,
    double InsideDiameter,
    double OutsideDiameter,
    double Thickness,
    string Grade,
    string Material) : IFastenerSpec
{
    double IFastenerSpec.Pitch => Size.CoarsePitch; // no thread: never shown or saved

    ThreadMode IFastenerSpec.ThreadMode => ThreadMode.None;

    bool IFastenerSpec.LeftHand => false;

    /// <summary>ISO 7090 only: 30 degree chamfer on the outer edge of the top face.</summary>
    public bool Chamfered => Type.Id == "iso7090";
}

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
    IFastenerSpec? Spec)
{
    public bool IsValid => Problems.Count == 0 && Spec is not null;

    /// <summary>The resolved screw or bolt, or null.</summary>
    public HexFastenerSpec? Screw => Spec as HexFastenerSpec;

    /// <summary>The resolved nut, or null.</summary>
    public NutSpec? Nut => Spec as NutSpec;

    /// <summary>The resolved washer, or null.</summary>
    public WasherSpec? Washer => Spec as WasherSpec;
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
