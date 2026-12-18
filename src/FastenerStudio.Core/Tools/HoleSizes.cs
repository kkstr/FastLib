using System.Globalization;
using FastenerStudio.Core.Fasteners;

namespace FastenerStudio.Core.Tools;

/// <summary>The holes for a metric screw.</summary>
public sealed record HoleAnswer(
    string Size,
    double Diameter,
    double Pitch,
    double? Fine,
    double? Medium,
    double? Coarse,
    double MinorDiameter,
    double TapDrill,
    IReadOnlyList<string> Notes);

/// <summary>
/// Clearance holes of ISO 273 (fine, medium and coarse series: tolerance classes H12, H13 and H14) and the core
/// hole for a tapped one. The clearance figures are those of ISO 273 as tabulated by Albany County Fasteners'
/// clearance hole chart (M1.6 to M30); sizes it doesn't list are not given. Check against your copy.
/// </summary>
public static class HoleSizes
{
    // d, fine, medium, coarse (mm)
    private static readonly (string Size, double Fine, double Medium, double Coarse)[] Clearance =
    [
        ("M1.6", 1.7, 1.8, 2.0), ("M2", 2.2, 2.4, 2.6), ("M2.5", 2.7, 2.9, 3.1), ("M3", 3.2, 3.4, 3.6),
        ("M4", 4.3, 4.5, 4.8), ("M5", 5.3, 5.5, 5.8), ("M6", 6.4, 6.6, 7.0), ("M8", 8.4, 9.0, 10.0),
        ("M10", 10.5, 11.0, 12.0), ("M12", 13.0, 13.5, 14.5), ("M14", 15.0, 15.5, 16.5), ("M16", 17.0, 17.5, 18.5),
        ("M20", 21.0, 22.0, 24.0), ("M24", 25.0, 26.0, 28.0), ("M30", 31.0, 33.0, 35.0),
    ];

    /// <summary>The sizes offered: the program's own metric sizes.</summary>
    public static IReadOnlyList<MetricSize> Sizes => MetricData.Sizes;

    public static HoleAnswer? Answer(string size, double? pitch)
    {
        var metric = MetricData.Find(size);
        if (metric is null)
        {
            return null;
        }

        var p = pitch ?? metric.CoarsePitch;
        var row = Array.Find(Clearance, c => string.Equals(c.Size, metric.Label, StringComparison.OrdinalIgnoreCase));
        var notes = new List<string>();
        if (row.Size is null)
        {
            notes.Add($"{metric.Label} isn’t in the clearance table this program carries.");
        }

        var nonStandard = !MetricData.FinePitches(metric.Label).Contains(p) && Math.Abs(p - metric.CoarsePitch) > 1e-9;
        if (nonStandard)
        {
            notes.Add($"Pitch {p.ToString("0.##", CultureInfo.InvariantCulture)} isn’t a standard one for {metric.Label}.");
        }

        // The tap drill is the usual d - pitch (rounded to 0.1 mm): common practice, not a figure of ISO 724
        var minor = MetricData.InternalMinorDiameter(metric.D, p);
        var drill = Math.Round(metric.D - p, 1, MidpointRounding.AwayFromZero);
        return new HoleAnswer(
            metric.Label, metric.D, p,
            row.Size is null ? null : row.Fine, row.Size is null ? null : row.Medium, row.Size is null ? null : row.Coarse,
            minor, drill, notes);
    }
}
