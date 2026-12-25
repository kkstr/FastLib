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

    /// <summary>Dowel pin diameters (PIN_LABELS in the macro); no thread or hex values.</summary>
    public static IReadOnlyList<MetricSize> PinSizes { get; } =
        [.. new[] { "2", "2.5", "3", "4", "5", "6", "8", "10", "12", "16", "20", "25", "30" }
            .Select(l => new MetricSize(l, double.Parse(l, System.Globalization.CultureInfo.InvariantCulture), 0, 0, 0))];

    // PIN_C in the macro, aligned with PinSizes.
    private static readonly double[] PinC = [0.35, 0.4, 0.5, 0.63, 0.8, 1.2, 1.6, 2, 2.5, 3, 3.5, 4, 5];

    /// <summary>Standard end chamfer c for a size from <see cref="PinSizes"/>.</summary>
    public static double PinChamfer(MetricSize size) => PinC[PinSizes.ToList().IndexOf(size)];

    /// <summary>ISO 261 pitch series, coarsest first.</summary>
    public static IReadOnlyList<double> PitchSeries { get; } =
        [4, 3.5, 3, 2.5, 2, 1.75, 1.5, 1.25, 1, 0.8, 0.75, 0.7, 0.6, 0.5, 0.45, 0.4, 0.35, 0.25, 0.2];

    /// <summary>Standard lengths offered (mm).</summary>
    public static IReadOnlyList<double> StandardLengths { get; } =
        [3, 4, 5, 6, 8, 10, 12, 16, 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70,
         80, 90, 100, 110, 120, 130, 140, 150, 160, 180, 200, 220, 240, 260, 280, 300];

    // Nut tables (mm), aligned with Sizes M2..M30; null = not in that standard. From the macro's
    // NUT_M / NUT_DW (ISO 4032), THIN_M (4035), HIGH_M (4033), NUTC_M (4034), FLN_* (4161).
    internal static readonly double?[] NutM = [1.6, 2, 2.4, 3.2, 4.7, 5.2, 6.8, 8.4, 10.8, 12.8, 14.8, 18, 21.5, 25.6];
    internal static readonly double?[] NutDw = [3.1, 4.1, 4.6, 5.9, 6.9, 8.9, 11.6, 14.6, 16.6, 19.6, 22.5, 27.7, 33.2, 42.7];
    internal static readonly double?[] ThinM = [1.2, 1.6, 1.8, 2.2, 2.7, 3.2, 4, 5, 6, 7, 8, 10, 12, 15];
    internal static readonly double?[] HighM = [null, null, null, null, 5.1, 5.7, 7.5, 9.3, 12, 14.1, 16.4, 20.3, 23.9, 28.6];
    internal static readonly double?[] GradeCM = [null, null, null, null, 5.6, 6.4, 7.9, 9.5, 12.2, 13.9, 15.9, 19, 22.3, 26.4];
    internal static readonly double?[] FlangeNutS = [null, null, null, null, 8, 10, 13, 15, 18, 21, 24, 30, null, null];
    internal static readonly double?[] FlangeNutM = [null, null, null, null, 5, 6, 8, 10, 12, 14, 16, 20, null, null];
    internal static readonly double?[] FlangeNutDc = [null, null, null, null, 11.8, 14.2, 17.9, 21.8, 26, 29.9, 34.5, 42.8, null, null];
    internal static readonly double?[] FlangeNutC = [null, null, null, null, 1, 1.1, 1.2, 1.5, 1.8, 2.1, 2.4, 3, null, null];

    // Washer tables (mm), aligned with Sizes: inside dia d1, outside d2, thickness h. From the macro's
    // SHCS_* (ISO 4762), CSK_* (ISO 10642), BTN_* (ISO 7380-1, also k / socket of 7380-2), BTN2_* (ISO 7380-2).
    internal static readonly double?[] ShcsDk = [3.8, 4.5, 5.5, 7, 8.5, 10, 13, 16, 18, 21, 24, 30, 36, 45];
    internal static readonly double?[] ShcsS = [1.5, 2, 2.5, 3, 4, 5, 6, 8, 10, 12, 14, 17, 19, 22];
    internal static readonly double?[] ShcsT = [1, 1.1, 1.3, 2, 2.5, 3, 4, 5, 6, 7, 8, 10, 12, 15.5];
    internal static readonly double?[] CskDk = [4.7, 5.88, 6.72, 8.96, 11.2, 13.44, 17.92, 22.4, 26.88, 30.8, 33.6, 40.32, null, null];
    internal static readonly double?[] CskS = [1.3, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10, 10, 12, null, null];
    internal static readonly double?[] CskT = [0.75, 1, 1.1, 1.5, 1.9, 2.2, 3, 3.6, 4.3, 4.5, 4.8, 5.6, null, null];
    internal static readonly double?[] ButtonDk = [null, null, 5.7, 7.6, 9.5, 10.5, 14, 17.5, 21, null, 28, null, null, null];
    internal static readonly double?[] ButtonK = [null, null, 1.65, 2.2, 2.75, 3.3, 4.4, 5.5, 6.6, null, 8.8, null, null, null];
    internal static readonly double?[] ButtonS = [null, null, 2, 2.5, 3, 4, 5, 6, 8, null, 10, null, null, null];
    internal static readonly double?[] ButtonT = [null, null, 1.04, 1.3, 1.56, 2.08, 2.6, 3.12, 4.16, null, 5.2, null, null, null];
    internal static readonly double?[] CollarButtonDk = [null, null, 5.2, 7.2, 8.8, 10, 13.2, 16.5, 19.4, null, 26, null, null, null];
    internal static readonly double?[] CollarButtonDc = [null, null, 6.9, 9.4, 11.8, 13.6, 17.8, 21.9, 26, null, 34, null, null, null];
    internal static readonly double?[] CollarButtonC = [null, null, 0.7, 0.8, 1, 1.2, 1.5, 2, 2.4, null, 2.8, null, null, null];

    // Overall height h max of ISO 7040:2012, table 1 (the 2025 edition has M5 and M20 higher). Not the macro's NYL_H: from
    // M10 up that had 11.5, 14, 16, 18, 22, 27, 32, of which some are DIN 982's (corrected 2026-12-25).
    internal static readonly double?[] NylocH = [null, null, 4.5, 6, 6.8, 8, 9.5, 11.9, 14.9, 17, 19.1, 22.8, 27.1, 32.6];

    // SET_* (ISO 4026 - 4029): socket s and depth t, point diameter dp, dog length z, cup diameter dz.
    internal static readonly double?[] SetS = [0.9, 1.3, 1.5, 2, 2.5, 3, 4, 5, 6, null, 8, 10, 12, null];
    internal static readonly double?[] SetT = [0.8, 1.2, 1.2, 1.5, 2, 2, 3, 4, 4.8, null, 6.4, 8, 10, null];
    internal static readonly double?[] SetDp = [1, 1.5, 2, 2.5, 3.5, 4, 5.5, 7, 8.5, null, 12, 15, 18, null];
    internal static readonly double?[] SetZ = [0.5, 0.63, 0.75, 1, 1.25, 1.5, 2, 2.5, 3, null, 4, 5, 6, null];
    internal static readonly double?[] SetDz = [1, 1.2, 1.4, 2, 2.5, 3, 5, 6, 8, null, 10, 14, 16, null];

    // W89_* (ISO 7089 / 7090), W92_* (7092, same d1), W93_* (7093-1), W94_* (7094).
    internal static readonly double?[] W89D1 = [2.2, 2.7, 3.2, 4.3, 5.3, 6.4, 8.4, 10.5, 13, 15, 17, 21, 25, 31];
    internal static readonly double?[] W89D2 = [5, 6, 7, 9, 10, 12, 16, 20, 24, 28, 30, 37, 44, 56];
    internal static readonly double?[] W89H = [0.3, 0.5, 0.5, 0.8, 1, 1.6, 1.6, 2, 2.5, 2.5, 3, 3, 4, 4];
    internal static readonly double?[] W92D2 = [4.5, 5, 6, 8, 9, 11, 15, 18, 20, 24, 28, 34, 39, 50];
    internal static readonly double?[] W92H = [0.3, 0.5, 0.5, 0.5, 1, 1.6, 1.6, 1.6, 2, 2.5, 2.5, 3, 4, 4];
    // ISO 7093-1:2000, tables 1 and 2. The macro had DIN 9021's M5 thickness (1.2) and M20 / M24 holes (22, 26), corrected 2026-12-25.
    internal static readonly double?[] W93D1 = [null, null, 3.2, 4.3, 5.3, 6.4, 8.4, 10.5, 13, 15, 17, 21, 25, 33];
    internal static readonly double?[] W93D2 = [null, null, 9, 12, 15, 18, 24, 30, 37, 44, 50, 60, 72, 92];
    internal static readonly double?[] W93H = [null, null, 0.8, 1, 1, 1.6, 2, 2.5, 3, 3, 3, 4, 5, 6];
    internal static readonly double?[] W94D1 = [null, null, null, null, 5.5, 6.6, 9, 11, 13.5, 15.5, 17.5, 22, 26, 33];
    internal static readonly double?[] W94D2 = [null, null, null, null, 18, 22, 28, 34, 44, 50, 56, 72, 85, 105];
    internal static readonly double?[] W94H = [null, null, null, null, 2, 2, 3, 3, 4, 4, 5, 6, 6, 6];

    public static int IndexOf(MetricSize size) => Sizes.ToList().IndexOf(size);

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
