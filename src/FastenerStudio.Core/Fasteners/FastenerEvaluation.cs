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

/// <summary>A fastener with a length: screws, bolts and set screws.</summary>
public interface ILengthSpec : IFastenerSpec
{
    /// <summary>Under the head; overall for countersunk and set screws.</summary>
    double Length { get; }
}

/// <summary>A headed screw or bolt: has a length, a shank thread and a tip chamfer.</summary>
public interface IScrewSpec : ILengthSpec
{
    /// <summary>Length of the shank below the z = 0 seating plane.</summary>
    double ShankLength { get; }

    double ThreadLength { get; }

    double TipChamfer { get; }

    bool TipChamferOn { get; }

    bool IsPartiallyThreaded => ThreadLength < ShankLength - 0.01;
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
    double FlangeThickness = 0) : IScrewSpec
{
    public double D => Size.D;

    public double ShankLength => Length;

    public bool HasFlange => FlangeDiameter > 0;

    public bool IsCoarse => Math.Abs(Pitch - Size.CoarsePitch) < 1e-9;

    public bool IsPartiallyThreaded => ThreadLength < Length - 0.01;
}

/// <summary>Everything resolved for one socket head, countersunk or button head screw (mm). z = 0 is the
/// underside of the head (where the cone starts on a countersunk screw), head to +Z, shank to -Z.</summary>
public sealed record SocketScrewSpec(
    FastenerType Type,
    MetricSize Size,
    double Pitch,
    double Length,
    double HeadDiameter,
    double HeadHeight,
    double SocketAcrossFlats,
    double SocketDepth,
    double CollarDiameter,
    double CollarThickness,
    double ThreadLength,
    double TipChamfer,
    string Grade,
    string Material,
    ThreadMode ThreadMode,
    bool LeftHand,
    bool TipChamferOn,
    bool HeadFinishOn) : IScrewSpec
{
    public double D => Size.D;

    public bool IsCountersunk => Type.Family == FastenerFamily.Countersunk;

    public bool HasCollar => CollarDiameter > 0;

    /// <summary>A countersunk screw is measured overall, so its head comes out of the length.</summary>
    public double ShankLength => IsCountersunk ? Length - HeadHeight : Length;

    /// <summary>ISO 4762 only: chamfered socket mouth and rounded top edge (an option).</summary>
    public bool HasHeadFinish => HeadFinishOn && Type.Family == FastenerFamily.SocketHead;
}

/// <summary>Everything resolved for one socket set screw (mm). Point end at z = 0, socket end at z = -L.
/// Point values are 0 where the point type doesn't use them.</summary>
public sealed record SetScrewSpec(
    FastenerType Type,
    MetricSize Size,
    double Pitch,
    double Length,
    double SocketAcrossFlats,
    double SocketDepth,
    double PointDiameter,
    double DogLength,
    double CupDiameter,
    double EndChamfer,
    string Grade,
    string Material,
    ThreadMode ThreadMode,
    bool LeftHand) : ILengthSpec
{
    public double D => Size.D;

    /// <summary>Axial length of the point shape.</summary>
    public double PointLength => Type.Point switch
    {
        SetPoint.Flat => (D - PointDiameter) / 2,
        SetPoint.Cone => 0.45 * D,
        SetPoint.Dog => DogLength + ((D - PointDiameter) / 2),
        _ => (D - CupDiameter) / 2,
    };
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
    bool WasherFaceOn,
    double OverallHeight = 0) : IFastenerSpec
{
    public double D => Size.D;

    /// <summary>Lock nut: a collar above the hex holding a nylon ring (ISO 7040).</summary>
    public bool HasInsert => OverallHeight > 0;

    /// <summary>Outside radius of the lock nut collar (macro: 0.42 s).</summary>
    public double CollarRadius => 0.42 * AcrossFlats;

    /// <summary>Radius of the counterbore the nylon sits in (macro: 0.55 d).</summary>
    public double CounterboreRadius => 0.55 * D;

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

/// <summary>Everything resolved for one dowel pin (mm). One end at z = 0, the other at z = -L.</summary>
public sealed record PinSpec(
    FastenerType Type,
    MetricSize Size,
    double Length,
    double Chamfer,
    string Grade,
    string Material) : ILengthSpec
{
    public double D => Size.D;

    double IFastenerSpec.Pitch => 0; // no thread: never shown or saved

    ThreadMode IFastenerSpec.ThreadMode => ThreadMode.None;

    bool IFastenerSpec.LeftHand => false;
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

    /// <summary>Where the part departs from the standard (see <see cref="DesignChecker"/>).</summary>
    public IReadOnlyList<string> Deviations { get; init; } = [];

    /// <summary>The resolved screw or bolt, or null.</summary>
    public HexFastenerSpec? Screw => Spec as HexFastenerSpec;

    /// <summary>The resolved nut, or null.</summary>
    public NutSpec? Nut => Spec as NutSpec;

    /// <summary>The resolved washer, or null.</summary>
    public WasherSpec? Washer => Spec as WasherSpec;

    /// <summary>The resolved socket screw, or null.</summary>
    public SocketScrewSpec? Socket => Spec as SocketScrewSpec;

    /// <summary>The resolved set screw, or null.</summary>
    public SetScrewSpec? Set => Spec as SetScrewSpec;

    /// <summary>The resolved dowel pin, or null.</summary>
    public PinSpec? Pin => Spec as PinSpec;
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
