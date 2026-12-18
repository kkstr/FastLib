namespace FastenerStudio.Core.Fasteners;

public enum FastenerFamily
{
    /// <summary>Hex head screws and bolts (ISO 4017 / 4014 / 4018 / 4016).</summary>
    HexHead,

    /// <summary>Hex flange bolt (ISO 4162): hex head on a round bearing flange.</summary>
    HexFlange,

    /// <summary>Hex nuts (ISO 4032 / 4035 / 4033 / 4034).</summary>
    HexNut,

    /// <summary>Hex flange nut (ISO 4161).</summary>
    HexFlangeNut,

    /// <summary>Plain washers (ISO 7089 / 7090 / 7092 / 7093-1 / 7094).</summary>
    Washer,

    /// <summary>Socket head cap screw (ISO 4762, fine 12474).</summary>
    SocketHead,

    /// <summary>Socket countersunk head screw (ISO 10642).</summary>
    Countersunk,

    /// <summary>Socket button head screws, plain and with collar (ISO 7380-1 / -2).</summary>
    ButtonHead,

    /// <summary>Socket set screws (ISO 4026 - 4029).</summary>
    SetScrew,

    /// <summary>Nylon insert lock nut (ISO 7040, fine 10512).</summary>
    NylocNut,

    /// <summary>Parallel dowel pins (ISO 2338, hardened ISO 8734).</summary>
    DowelPin,
}

/// <summary>The end of a set screw.</summary>
public enum SetPoint
{
    None,
    Flat,
    Cone,
    Dog,
    Cup,
}

/// <summary>Set screw dimensions for one size (mm): socket, flat / dog point diameter, dog length, cup diameter.</summary>
public sealed record SetScrewData(double SocketAcrossFlats, double SocketDepth, double PointDiameter, double DogLength, double CupDiameter);

/// <summary>Socket screw head for one type and size (mm). Collar values are 0 when there is no collar.</summary>
public sealed record SocketHeadData(double HeadDiameter, double HeadHeight, double SocketAcrossFlats, double SocketDepth,
    double CollarDiameter = 0, double CollarThickness = 0);

/// <summary>Washer dimensions for one type and size (mm).</summary>
public sealed record WasherData(double InsideDiameter, double OutsideDiameter, double Thickness);

/// <summary>Nut dimensions for one type and size (mm). dw = washer face diameter (0 = none offered);
/// flange values 0 when there is no flange. A lock nut has Height for the hex and OverallHeight with the collar.</summary>
public sealed record NutData(double AcrossFlats, double Height, double WasherFaceDiameter, double FlangeDiameter = 0, double FlangeThickness = 0,
    double OverallHeight = 0);

/// <summary>Head dimensions for one type and size (mm). Flange values are 0 when there is no flange.</summary>
public sealed record HeadData(double AcrossFlats, double HeadHeight, double FlangeDiameter = 0, double FlangeThickness = 0);

/// <param name="Id">Stable key used by the UI and API, e.g. "iso4014".</param>
/// <param name="Name">Menu name.</param>
/// <param name="DescriptionName">Upper-case name used in the Description property.</param>
/// <param name="CoarseStandard">"ISO 4014".</param>
/// <param name="FineStandard">Fine-pitch standard, or null if none.</param>
/// <param name="Grades">Property classes offered.</param>
/// <param name="DefaultGrade">The usual one.</param>
/// <param name="PartiallyThreaded">Bolt with plain shank: thread length b per ISO 4014.</param>
/// <param name="MinDiameter">Smallest size made (grade C starts at M5).</param>
/// <param name="FullyThreadedAlternativeId">For bolts: the screw to offer when the bolt is too short.</param>
public sealed record FastenerType(
    string Id,
    string Name,
    string DescriptionName,
    string CoarseStandard,
    string? FineStandard,
    FastenerFamily Family,
    IReadOnlyList<string> Grades,
    string DefaultGrade,
    bool PartiallyThreaded,
    double MinDiameter = 0,
    string? FullyThreadedAlternativeId = null)
{
    /// <summary>The same part hardened, where that is a standard of its own: the page offers it as a tick box on
    /// this type, not as a second type.</summary>
    public string? HardenedId { get; init; }

    /// <summary>The short code that starts the part's name (owner 2026-12-18, instead of the standard, which is in the
    /// description): BT for any bolt or screw, NT nuts, FW washers, PN pins.</summary>
    public string Prefix => Family switch
    {
        FastenerFamily.HexNut or FastenerFamily.HexFlangeNut or FastenerFamily.NylocNut => "NT",
        FastenerFamily.Washer => "FW",
        FastenerFamily.DowelPin => "PN",
        _ => "BT",
    };

    /// <summary>A short tag at the end of the file name (after the grade), so that types that would otherwise be named
    /// alike stay apart: a hex bolt, a socket head screw and a set screw of one size, length and grade shared one name,
    /// and a vault cannot hold two files of one name. Pins need none: their grades differ.</summary>
    public string Tag => Tags.GetValueOrDefault(Id, "");

    /// <summary>The tag as it is added to a file name: "_HB", or nothing.</summary>
    public string TagSuffix => Tag.Length == 0 ? "" : "_" + Tag;

    private static readonly Dictionary<string, string> Tags = new()
    {
        ["iso4017"] = "HS",
        ["iso4014"] = "HB",
        ["iso4018"] = "HSC",
        ["iso4016"] = "HBC",
        ["iso4162"] = "FB",
        ["iso4762"] = "SH",
        ["iso10642"] = "CS",
        ["iso7380-1"] = "BH",
        ["iso7380-2"] = "BC",
        ["iso4026"] = "SSF",
        ["iso4027"] = "SSN",
        ["iso4028"] = "SSD",
        ["iso4029"] = "SSC",
        ["iso4032"] = "H",
        ["iso4035"] = "TH",
        ["iso4033"] = "H2",
        ["iso4034"] = "HC",
        ["iso4161"] = "FL",
        ["iso7040"] = "NY",
        ["iso7089"] = "N",
        ["iso7090"] = "NC",
        ["iso7092"] = "S",
        ["iso7093"] = "L",
        ["iso7094"] = "XL",
    };

    /// <summary>For the ribbon button.</summary>
    public string ShortName => ShortNames.GetValueOrDefault(Id, Name);

    /// <summary>The ribbon group it belongs to.</summary>
    public string Group => Family switch
    {
        FastenerFamily.HexHead or FastenerFamily.HexFlange => "Hex head",
        FastenerFamily.SocketHead or FastenerFamily.Countersunk or FastenerFamily.ButtonHead => "Socket head",
        FastenerFamily.SetScrew => "Set screws",
        FastenerFamily.HexNut or FastenerFamily.HexFlangeNut or FastenerFamily.NylocNut => "Nuts",
        FastenerFamily.Washer => "Washers",
        _ => "Pins",
    };

    private static readonly Dictionary<string, string> ShortNames = new()
    {
        ["iso4017"] = "Hex Screw",
        ["iso4014"] = "Hex Bolt",
        ["iso4018"] = "Hex Screw C",
        ["iso4016"] = "Hex Bolt C",
        ["iso4162"] = "Flange Bolt",
        ["iso4032"] = "Hex Nut",
        ["iso4035"] = "Thin Nut",
        ["iso4033"] = "High Nut",
        ["iso4034"] = "Grade C Nut",
        ["iso4161"] = "Flange Nut",
        ["iso7089"] = "Washer",
        ["iso7090"] = "Chamfered",
        ["iso7092"] = "Small Series",
        ["iso7093"] = "Large Series",
        ["iso7094"] = "Extra Large",
        ["iso4762"] = "Cap Screw",
        ["iso10642"] = "Countersunk",
        ["iso7380-1"] = "Button Head",
        ["iso7380-2"] = "Button, Collar",
        ["iso4026"] = "Flat Point",
        ["iso4027"] = "Cone Point",
        ["iso4028"] = "Dog Point",
        ["iso4029"] = "Cup Point",
        ["iso7040"] = "Nyloc Nut",
        ["iso2338"] = "Dowel Pin",
        ["iso8734"] = "Hardened Pin",
    };

    public bool IsNut => Family is FastenerFamily.HexNut or FastenerFamily.HexFlangeNut or FastenerFamily.NylocNut;

    public bool IsWasher => Family == FastenerFamily.Washer;

    public bool IsSetScrew => Family == FastenerFamily.SetScrew;

    public bool IsPin => Family == FastenerFamily.DowelPin;

    /// <summary>Largest size made (ISO 8734 stops at 20).</summary>
    public double MaxDiameter { get; init; } = double.PositiveInfinity;

    /// <summary>Set screws only.</summary>
    public SetPoint Point { get; init; }

    /// <summary>Screws with a hex socket in the head.</summary>
    public bool IsSocketScrew => Family is FastenerFamily.SocketHead or FastenerFamily.Countersunk or FastenerFamily.ButtonHead;

    /// <summary>Washers and pins have no thread, pitch or hand.</summary>
    public bool HasThread => !IsWasher && !IsPin;

    /// <summary>Screws, bolts and pins have a length; nuts and washers don't.</summary>
    public bool NeedsLength => !IsNut && !IsWasher;

    /// <summary>Which options the UI offers: tip, head (chamfers), headFinish (socket head), nutChamfer,
    /// countersink, washerFace.</summary>
    public IReadOnlyList<string> OptionFlags => IsWasher || IsSetScrew || IsPin ? []
        : IsNut ? (WasherFaceOffered ? ["nutChamfer", "countersink", "washerFace"] : ["nutChamfer", "countersink"])
        : Family == FastenerFamily.SocketHead ? ["tip", "headFinish"]
        : IsSocketScrew ? ["tip"]
        : ["tip", "head"];

    /// <summary>ISO 4032 / 4033 / 4034 nuts can have a washer face on the bearing side.</summary>
    public bool WasherFaceOffered { get; init; }

    public string Label => FineStandard is null
        ? $"{Name}  ({CoarseStandard})"
        : $"{Name}  ({CoarseStandard} / {FineStandard[4..]})";
}

/// <summary>Fastener types ported so far (Stage 3 adds families one at a time).</summary>
public static class FastenerTypes
{
    private static readonly string[] HexGrades = ["5.6", "8.8", "10.9", "A2-70", "A4-70", "A4-80"];
    private static readonly string[] GradeCGrades = ["4.6", "4.8"];
    private static readonly string[] FlangeGrades = ["8.8", "10.9", "A2-70"];
    private static readonly string[] WasherGrades = ["200 HV", "300 HV", "A2", "A4"];
    private static readonly string[] SocketHeadGrades = ["8.8", "10.9", "12.9", "A2-70", "A4-70", "A4-80"];
    private static readonly string[] SocketGrades = ["8.8", "10.9", "12.9", "A2-70", "A4-70"];
    private static readonly string[] SetGrades = ["45H", "A1-12H", "A2-21H", "A4-21H"];
    private static readonly string[] NylocGrades = ["5", "8", "10", "A2-70", "A4-70"];
    private static readonly string[] PinGrades = ["St", "A1"];
    private static readonly string[] HardPinGrades = ["A-St", "B-St", "C1"];

    // ISO 4162 (FLB_S / FLB_K / FLB_DC / FLB_C in the macro): s, k, dc, c
    private static readonly Dictionary<string, HeadData> FlangeBolt = new(StringComparer.OrdinalIgnoreCase)
    {
        ["M5"] = new(7, 5.6, 11.4, 1),
        ["M6"] = new(8, 6.8, 13.6, 1.1),
        ["M8"] = new(10, 8.5, 17, 1.2),
        ["M10"] = new(13, 9.7, 20.8, 1.5),
        ["M12"] = new(15, 11.9, 24.7, 1.8),
        ["M14"] = new(18, 12.9, 28.6, 2.1),
        ["M16"] = new(21, 15.1, 32.8, 2.4),
    };

    public static IReadOnlyList<FastenerType> All { get; } =
    [
        new("iso4017", "Hex head screw, fully threaded", "HEX HEAD SCREW", "ISO 4017", "ISO 8676",
            FastenerFamily.HexHead, HexGrades, "8.8", PartiallyThreaded: false),
        new("iso4014", "Hex head bolt, partially threaded", "HEX HEAD BOLT", "ISO 4014", "ISO 8765",
            FastenerFamily.HexHead, HexGrades, "8.8", PartiallyThreaded: true, FullyThreadedAlternativeId: "iso4017"),
        new("iso4018", "Hex head screw, grade C", "HEX HEAD SCREW GRADE C", "ISO 4018", null,
            FastenerFamily.HexHead, GradeCGrades, "4.6", PartiallyThreaded: false, MinDiameter: 5),
        new("iso4016", "Hex head bolt, grade C", "HEX HEAD BOLT GRADE C", "ISO 4016", null,
            FastenerFamily.HexHead, GradeCGrades, "4.6", PartiallyThreaded: true, MinDiameter: 5,
            FullyThreadedAlternativeId: "iso4018"),
        // Short flange bolts are simply threaded further up (no switch to a screw), as in the macro.
        new("iso4162", "Hex flange bolt", "HEX FLANGE BOLT", "ISO 4162", null,
            FastenerFamily.HexFlange, FlangeGrades, "8.8", PartiallyThreaded: true),
        new("iso4032", "Hex nut", "HEX NUT", "ISO 4032", "ISO 8673",
            FastenerFamily.HexNut, ["6", "8", "10", "A2-70", "A4-70", "A4-80"], "8", PartiallyThreaded: false) { WasherFaceOffered = true },
        new("iso4035", "Hex thin (jam) nut", "HEX THIN NUT", "ISO 4035", "ISO 8675",
            FastenerFamily.HexNut, ["04", "05", "A2-035", "A4-035"], "04", PartiallyThreaded: false),
        new("iso4033", "Hex nut, style 2 (high)", "HEX NUT STYLE 2", "ISO 4033", "ISO 8674",
            FastenerFamily.HexNut, ["9", "10", "12"], "10", PartiallyThreaded: false) { WasherFaceOffered = true },
        new("iso4034", "Hex nut, grade C", "HEX NUT GRADE C", "ISO 4034", null,
            FastenerFamily.HexNut, ["4", "5"], "5", PartiallyThreaded: false, MinDiameter: 5) { WasherFaceOffered = true },
        new("iso4161", "Hex flange nut", "HEX FLANGE NUT", "ISO 4161", null,
            FastenerFamily.HexFlangeNut, ["8", "10", "12", "A2-70"], "8", PartiallyThreaded: false),
        new("iso7089", "Plain washer", "PLAIN WASHER", "ISO 7089", null,
            FastenerFamily.Washer, WasherGrades, "200 HV", PartiallyThreaded: false),
        new("iso7090", "Plain washer, chamfered", "PLAIN WASHER CHAMFERED", "ISO 7090", null,
            FastenerFamily.Washer, WasherGrades, "200 HV", PartiallyThreaded: false, MinDiameter: 5),
        new("iso7092", "Plain washer, small series", "PLAIN WASHER SMALL", "ISO 7092", null,
            FastenerFamily.Washer, WasherGrades, "200 HV", PartiallyThreaded: false),
        new("iso7093", "Plain washer, large series", "PLAIN WASHER LARGE", "ISO 7093-1", null,
            FastenerFamily.Washer, WasherGrades, "200 HV", PartiallyThreaded: false),
        new("iso7094", "Plain washer, extra large", "PLAIN WASHER EXTRA LARGE", "ISO 7094", null,
            FastenerFamily.Washer, ["100 HV"], "100 HV", PartiallyThreaded: false),
        new("iso4762", "Socket head cap screw", "SOCKET HEAD CAP SCREW", "ISO 4762", "ISO 12474",
            FastenerFamily.SocketHead, SocketHeadGrades, "12.9", PartiallyThreaded: false),
        new("iso10642", "Socket countersunk head screw", "SOCKET COUNTERSUNK SCREW", "ISO 10642", null,
            FastenerFamily.Countersunk, SocketGrades, "10.9", PartiallyThreaded: false),
        new("iso7380-1", "Socket button head screw", "SOCKET BUTTON HEAD SCREW", "ISO 7380-1", null,
            FastenerFamily.ButtonHead, SocketGrades, "10.9", PartiallyThreaded: false),
        new("iso7380-2", "Socket button head screw with collar", "SOCKET BUTTON HEAD SCREW WITH COLLAR", "ISO 7380-2", null,
            FastenerFamily.ButtonHead, SocketGrades, "10.9", PartiallyThreaded: false),
        new("iso4026", "Set screw, flat point", "SET SCREW FLAT POINT", "ISO 4026", null,
            FastenerFamily.SetScrew, SetGrades, "45H", PartiallyThreaded: false) { Point = SetPoint.Flat },
        new("iso4027", "Set screw, cone point", "SET SCREW CONE POINT", "ISO 4027", null,
            FastenerFamily.SetScrew, SetGrades, "45H", PartiallyThreaded: false) { Point = SetPoint.Cone },
        new("iso4028", "Set screw, dog point", "SET SCREW DOG POINT", "ISO 4028", null,
            FastenerFamily.SetScrew, SetGrades, "45H", PartiallyThreaded: false) { Point = SetPoint.Dog },
        new("iso4029", "Set screw, cup point", "SET SCREW CUP POINT", "ISO 4029", null,
            FastenerFamily.SetScrew, SetGrades, "45H", PartiallyThreaded: false) { Point = SetPoint.Cup },
        new("iso7040", "Nylon insert lock nut", "NYLON INSERT LOCK NUT", "ISO 7040", "ISO 10512",
            FastenerFamily.NylocNut, NylocGrades, "8", PartiallyThreaded: false),
        new("iso2338", "Dowel pin", "DOWEL PIN", "ISO 2338", null,
            FastenerFamily.DowelPin, PinGrades, "St", PartiallyThreaded: false) { HardenedId = "iso8734" },
        new("iso8734", "Dowel pin, hardened", "DOWEL PIN HARDENED", "ISO 8734", null,
            FastenerFamily.DowelPin, HardPinGrades, "A-St", PartiallyThreaded: false) { MaxDiameter = 20 },
    ];

    public static FastenerType? Find(string id) =>
        All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<MetricSize> SizesFor(FastenerType type) =>
        type.IsPin
            ? [.. MetricData.PinSizes.Where(s => s.D <= type.MaxDiameter)]
            : [.. MetricData.Sizes.Where(s => s.D >= type.MinDiameter && Covers(type, s))];

    private static bool Covers(FastenerType type, MetricSize size) =>
        type.IsNut ? Nut(type, size) is not null
        : type.IsWasher ? Washer(type, size) is not null
        : type.IsSocketScrew ? SocketHead(type, size) is not null
        : type.IsSetScrew ? SetScrew(type, size) is not null
        : Head(type, size) is not null;

    /// <summary>Set screw dimensions, or null when the standards don't cover the size.</summary>
    public static SetScrewData? SetScrew(FastenerType type, MetricSize size)
    {
        ArgumentNullException.ThrowIfNull(type);
        var i = MetricData.IndexOf(size);
        return type.IsSetScrew && i >= 0 && MetricData.SetS[i] is { } s
            ? new SetScrewData(s, MetricData.SetT[i]!.Value, MetricData.SetDp[i]!.Value, MetricData.SetZ[i]!.Value, MetricData.SetDz[i]!.Value)
            : null;
    }

    /// <summary>Standard socket screw head, or null when the standard doesn't cover the size.</summary>
    public static SocketHeadData? SocketHead(FastenerType type, MetricSize size)
    {
        ArgumentNullException.ThrowIfNull(type);
        var i = MetricData.IndexOf(size);
        if (i < 0)
        {
            return null;
        }

        return type.Id switch
        {
            "iso4762" => new SocketHeadData(MetricData.ShcsDk[i]!.Value, size.D, MetricData.ShcsS[i]!.Value, MetricData.ShcsT[i]!.Value),
            // 90 degree head: the height follows from the diameter
            "iso10642" => MetricData.CskDk[i] is { } dk
                ? new SocketHeadData(dk, (dk - size.D) / 2, MetricData.CskS[i]!.Value, MetricData.CskT[i]!.Value)
                : null,
            "iso7380-1" => MetricData.ButtonDk[i] is { } dk
                ? new SocketHeadData(dk, MetricData.ButtonK[i]!.Value, MetricData.ButtonS[i]!.Value, MetricData.ButtonT[i]!.Value)
                : null,
            "iso7380-2" => MetricData.CollarButtonDk[i] is { } dk
                ? new SocketHeadData(dk, MetricData.ButtonK[i]!.Value, MetricData.ButtonS[i]!.Value, MetricData.ButtonT[i]!.Value,
                    MetricData.CollarButtonDc[i]!.Value, MetricData.CollarButtonC[i]!.Value)
                : null,
            _ => null,
        };
    }

    /// <summary>Standard washer dimensions, or null when the standard doesn't cover the size.</summary>
    public static WasherData? Washer(FastenerType type, MetricSize size)
    {
        ArgumentNullException.ThrowIfNull(type);
        var i = MetricData.IndexOf(size);
        if (i < 0)
        {
            return null;
        }

        var (d1, d2, h) = type.Id switch
        {
            "iso7089" or "iso7090" => (MetricData.W89D1[i], MetricData.W89D2[i], MetricData.W89H[i]),
            "iso7092" => (MetricData.W89D1[i], MetricData.W92D2[i], MetricData.W92H[i]),
            "iso7093" => (MetricData.W93D1[i], MetricData.W93D2[i], MetricData.W93H[i]),
            "iso7094" => (MetricData.W94D1[i], MetricData.W94D2[i], MetricData.W94H[i]),
            _ => (null, null, null),
        };
        return d1 is { } inside && d2 is { } outside && h is { } thick ? new WasherData(inside, outside, thick) : null;
    }

    /// <summary>Standard nut dimensions, or null when the standard doesn't cover the size.</summary>
    public static NutData? Nut(FastenerType type, MetricSize size)
    {
        ArgumentNullException.ThrowIfNull(type);
        var i = MetricData.IndexOf(size);
        if (i < 0)
        {
            return null;
        }

        return type.Id switch
        {
            "iso4032" => new NutData(size.HexS, MetricData.NutM[i]!.Value, MetricData.NutDw[i]!.Value),
            "iso4035" => new NutData(size.HexS, MetricData.ThinM[i]!.Value, 0),
            "iso4033" => MetricData.HighM[i] is { } m ? new NutData(size.HexS, m, MetricData.NutDw[i]!.Value) : null,
            "iso4034" => MetricData.GradeCM[i] is { } m ? new NutData(size.HexS, m, MetricData.NutDw[i]!.Value) : null,
            "iso4161" => MetricData.FlangeNutS[i] is { } s
                ? new NutData(s, MetricData.FlangeNutM[i]!.Value, 0, MetricData.FlangeNutDc[i]!.Value, MetricData.FlangeNutC[i]!.Value)
                : null,
            "iso7040" => MetricData.NylocH[i] is { } h
                ? new NutData(size.HexS, MetricData.NutM[i]!.Value, 0, OverallHeight: h)
                : null,
            _ => null,
        };
    }

    /// <summary>Standard head dimensions, or null when the standard doesn't cover the size.</summary>
    public static HeadData? Head(FastenerType type, MetricSize size)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(size);
        return type.Family switch
        {
            FastenerFamily.HexHead => new HeadData(size.HexS, size.HexK),
            FastenerFamily.HexFlange => FlangeBolt.GetValueOrDefault(size.Label),
            _ => null, // nuts: see Nut()
        };
    }

    /// <summary>Material that goes with a grade: stainless grades start A1 / A2 / A4.</summary>
    public static string MaterialForGrade(string grade) => grade.ToUpperInvariant() switch
    {
        var g when g.StartsWith("A1", StringComparison.Ordinal) || g.StartsWith("A2", StringComparison.Ordinal) => "AISI 304",
        var g when g.StartsWith("A4", StringComparison.Ordinal) => "AISI 316 Stainless Steel Sheet (SS)",
        _ => DefaultMaterial,
    };

    public const string DefaultMaterial = "Plain Carbon Steel";
}
