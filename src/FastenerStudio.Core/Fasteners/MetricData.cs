namespace FastenerStudio.Core.Fasteners;

/// <summary>One metric size row (mm). Hex values are ISO 4014 / 4017 / 4032 nominal.</summary>
/// <param name="Label">"M10".</param>
/// <param name="D">Nominal diameter.</param>
/// <param name="CoarsePitch">ISO 261 coarse pitch.</param>
/// <param name="HexS">Hex across flats s.</param>
/// <param name="HexK">Hex head height k.</param>
public sealed record MetricSize(string Label, double D, double CoarsePitch, double HexS, double HexK);

/// <summary>
/// Standards data ported from FastenerGenerator.bas (MET_*, HEX_*, PITCH_SERIES, FinePitches, StdLengths).
/// Nominal values: check critical values against your copy of the standard before release.
/// </summary>
public static class MetricData
{
    public static IReadOnlyList<MetricSize> Sizes { get; } =
    [
        new("M2", 2, 0.4, 4, 1.4),
        new("M2.5", 2.5, 0.45, 5, 1.7),
        new("M3", 3, 0.5, 5.5, 2),
        new("M4", 4, 0.7, 7, 2.8),
        new("M5", 5, 0.8, 8, 3.5),
        new("M6", 6, 1, 10, 4),
        new("M8", 8, 1.25, 13, 5.3),
        new("M10", 10, 1.5, 16, 6.4),
        new("M12", 12, 1.75, 18, 7.5),
        new("M14", 14, 2, 21, 8.8),
        new("M16", 16, 2, 24, 10),
        new("M20", 20, 2.5, 30, 12.5),
        new("M24", 24, 3, 36, 15),
        new("M30", 30, 3.5, 46, 18.7),
    ];

    /// <summary>ISO 261 pitch series, coarsest first.</summary>
    public static IReadOnlyList<double> PitchSeries { get; } =
        [4, 3.5, 3, 2.5, 2, 1.75, 1.5, 1.25, 1, 0.8, 0.75, 0.7, 0.6, 0.5, 0.45, 0.4, 0.35, 0.25, 0.2];

    /// <summary>Standard lengths offered (mm).</summary>
    public static IReadOnlyList<double> StandardLengths { get; } =
        [3, 4, 5, 6, 8, 10, 12, 16, 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70,
         80, 90, 100, 110, 120, 130, 140, 150, 160, 180, 200, 220, 240, 260, 280, 300];

    public static MetricSize? Find(string label) =>
        Sizes.FirstOrDefault(s => string.Equals(s.Label, label, StringComparison.OrdinalIgnoreCase));

    /// <summary>ISO 261 fine pitches covered by the fine-pitch fastener standards (from M8).</summary>
    public static IReadOnlyList<double> FinePitches(string label) => label.ToUpperInvariant() switch
    {
        "M8" => [1],
        "M10" => [1.25, 1],
        "M12" => [1.5, 1.25],
        "M14" => [1.5],
        "M16" => [1.5],
        "M20" => [1.5, 2],
        "M24" => [2],
        "M30" => [2],
        _ => [],
    };

    /// <summary>The next pitch in the ISO 261 series: -1 = one coarser, +1 = one finer; null if none.</summary>
    public static double? PitchStep(double pitch, int steps)
    {
        for (var i = 0; i < PitchSeries.Count; i++)
        {
            if (Math.Abs(PitchSeries[i] - pitch) < 1e-6)
            {
                var j = i + steps;
                return j >= 0 && j < PitchSeries.Count ? PitchSeries[j] : null;
            }
        }

        return null;
    }

    /// <summary>ISO internal minor diameter D1.</summary>
    public static double InternalMinorDiameter(double d, double pitch) => d - (1.082532 * pitch);

    /// <summary>ISO external minor diameter d3.</summary>
    public static double ExternalMinorDiameter(double d, double pitch) => d - (1.226869 * pitch);
}
