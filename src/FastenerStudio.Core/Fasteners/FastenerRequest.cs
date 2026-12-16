namespace FastenerStudio.Core.Fasteners;

public enum ThreadMode
{
    None,
    Cosmetic,
    Modelled,
}

/// <summary>What the user asked for. Everything optional falls back to the standard.</summary>
/// <param name="TypeId">e.g. "iso4014".</param>
/// <param name="Size">e.g. "M10".</param>
/// <param name="Pitch">mm; null = coarse.</param>
/// <param name="Length">mm under the head; null = the type's usual length for the size. Ignored for nuts.</param>
/// <param name="Grade">Property class; null or not offered for the type = the usual one.</param>
/// <param name="Material">SOLIDWORKS material name; null = follows the grade (stainless grades -> AISI 304/316).</param>
/// <param name="Dimensions">Overrides by key (see <see cref="DimensionKeys"/>); any change marks the part CUSTOM.
/// Non-positive values are ignored, as in the macro.</param>
public sealed record FastenerRequest(
    string TypeId,
    string Size,
    double? Pitch = null,
    double? Length = null,
    string? Grade = null,
    string? Material = null,
    ThreadMode ThreadMode = ThreadMode.Modelled,
    bool LeftHand = false,
    bool TipChamfer = true,
    bool HeadChamfer = true,
    IReadOnlyDictionary<string, double>? Dimensions = null,
    bool NutChamfer = true,
    bool NutCountersink = true,
    bool WasherFace = false);

/// <summary>Keys of the editable dimensions (same keys as the VBA macro's DimKeys).</summary>
public static class DimensionKeys
{
    public const string AcrossFlats = "s";
    public const string HeadHeight = "k";
    public const string FlangeDiameter = "dc";
    public const string FlangeThickness = "c";
    public const string NutHeight = "m";
    public const string WasherFaceDiameter = "dw";
    public const string InsideDiameter = "wd1";
    public const string OutsideDiameter = "wd2";
    public const string WasherThickness = "wh";
    public const string HeadDiameter = "dk";
    public const string SocketHeadHeight = "kSh";
    public const string SocketAcrossFlats = "sSock";
    public const string SocketDepth = "tSock";
    public const string PointDiameter = "dp";
    public const string DogLength = "zDog";
    public const string CupDiameter = "dz";
    public const string PinChamfer = "cPin";
    public const string OverallHeight = "hN";
    public const string ThreadLength = "thr";
    public const string TipChamfer = "tip";
    public const string HexChamferFaceFactor = "hexf";
    public const string HexChamferAngle = "hexa";
}
