using System.Globalization;

namespace FastenerStudio.Core.Recipes;

/// <summary>Measured solid reported by a CAD adapter, in mm / mm³.</summary>
/// <param name="ShellCount">Separate closed surfaces over all bodies: one per body unless a body has a
/// sealed cavity inside (e.g. a cut that ran into the part instead of out of it).</param>
public sealed record MeasuredGeometry(double VolumeMm3, Box3 BoundsMm, int BodyCount, int ShellCount);

/// <param name="Name">What was checked.</param>
/// <param name="Expected">Expected value, formatted for display.</param>
/// <param name="Actual">Measured value, formatted for display.</param>
/// <param name="Pass">True when within tolerance.</param>
public sealed record CheckResult(string Name, string Expected, string Actual, bool Pass);

/// <summary>
/// Compares a CAD build with what the core expects, so geometry can be verified without
/// looking at the model.
/// </summary>
public static class GeometryCheck
{
    public const double VolumeRelativeTolerance = 1e-4;
    public const double LengthToleranceMm = 1e-3;

    public static IReadOnlyList<CheckResult> Compare(ExpectedGeometry expected, MeasuredGeometry measured)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(measured);

        var e = expected.BoundsMm;
        var m = measured.BoundsMm;
        var cavities = measured.ShellCount - measured.BodyCount;
        var checks = new List<CheckResult>
        {
            new("Solid bodies", Fmt(expected.Bodies), Fmt(measured.BodyCount), measured.BodyCount == expected.Bodies),
            // Volume and extents can't tell a buried socket from an open one.
            new("Sealed cavities", "0", Fmt(cavities), cavities == 0),
        };
        if (expected.VolumeMm3 is { } volume)
        {
            checks.Add(new("Volume (mm³)", Fmt(volume), Fmt(measured.VolumeMm3),
                Math.Abs(measured.VolumeMm3 - volume) <= expected.VolumeTolerance * Math.Max(1, Math.Abs(volume))));
        }

        checks.AddRange(
        [
            Length("Z min (mm)", e.MinZ, m.MinZ, expected.LengthTolerance),
            Length("Z max (mm)", e.MaxZ, m.MaxZ, expected.LengthTolerance),
            Length("X min (mm)", e.MinX, m.MinX, expected.LengthTolerance),
            Length("X max (mm)", e.MaxX, m.MaxX, expected.LengthTolerance),
            Length("Y min (mm)", e.MinY, m.MinY, expected.LengthTolerance),
            Length("Y max (mm)", e.MaxY, m.MaxY, expected.LengthTolerance),
        ]);
        return checks;
    }

    /// <summary>The same idea for a sketch-only part: every curve drawn, with the right total length.</summary>
    public static IReadOnlyList<CheckResult> Compare(ExpectedSketch expected, MeasuredSketch measured)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(measured);
        var checks = new List<CheckResult>
        {
            new("Sketch curves", Fmt(expected.Curves), Fmt(measured.Curves), expected.Curves == measured.Curves),
            Length("Outline length (mm)", expected.LengthMm, measured.LengthMm, LengthToleranceMm),
        };
        if (expected.ConstructionLengthMm > 0 || measured.ConstructionLengthMm > 0)
        {
            checks.Add(Length("Construction length (mm)", expected.ConstructionLengthMm, measured.ConstructionLengthMm, LengthToleranceMm));
        }

        return checks;
    }

    private static CheckResult Length(string name, double expected, double actual, double tolerance) =>
        new(name, Fmt(expected), Fmt(actual), Math.Abs(actual - expected) <= tolerance);

    private static string Fmt(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
}
