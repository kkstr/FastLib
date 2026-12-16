namespace FastenerStudio.Core.Fasteners;

public enum FastenerFamily
{
    /// <summary>Hex head screws and bolts (ISO 4017 / 4014 / 4018 / 4016).</summary>
    HexHead,

    /// <summary>Hex flange bolt (ISO 4162): hex head on a round bearing flange.</summary>
    HexFlange,
}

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
    ];

    public static FastenerType? Find(string id) =>
        All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<MetricSize> SizesFor(FastenerType type) =>
        [.. MetricData.Sizes.Where(s => s.D >= type.MinDiameter && Head(type, s) is not null)];

    /// <summary>Standard head dimensions, or null when the standard doesn't cover the size.</summary>
    public static HeadData? Head(FastenerType type, MetricSize size)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(size);
        return type.Family switch
        {
            FastenerFamily.HexHead => new HeadData(size.HexS, size.HexK),
            FastenerFamily.HexFlange => FlangeBolt.GetValueOrDefault(size.Label),
            _ => null,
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
