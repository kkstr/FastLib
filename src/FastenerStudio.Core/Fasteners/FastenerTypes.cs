namespace FastenerStudio.Core.Fasteners;

public enum FastenerFamily
{
    /// <summary>Hex head screws and bolts (ISO 4017 / 4014 / 4018 / 4016).</summary>
    HexHead,
}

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
    ];

    public static FastenerType? Find(string id) =>
        All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<MetricSize> SizesFor(FastenerType type) =>
        [.. MetricData.Sizes.Where(s => s.D >= type.MinDiameter)];

    /// <summary>Material that goes with a grade: stainless grades start A1 / A2 / A4.</summary>
    public static string MaterialForGrade(string grade) => grade.ToUpperInvariant() switch
    {
        var g when g.StartsWith("A1", StringComparison.Ordinal) || g.StartsWith("A2", StringComparison.Ordinal) => "AISI 304",
        var g when g.StartsWith("A4", StringComparison.Ordinal) => "AISI 316 Stainless Steel Sheet (SS)",
        _ => DefaultMaterial,
    };

    public const string DefaultMaterial = "Plain Carbon Steel";
}
