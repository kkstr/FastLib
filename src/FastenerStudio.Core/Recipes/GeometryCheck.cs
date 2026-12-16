using System.Globalization;

namespace FastenerStudio.Core.Recipes;

/// <summary>Measured solid reported by a CAD adapter, in mm / mm³.</summary>
public sealed record MeasuredGeometry(double VolumeMm3, Box3 BoundsMm, int BodyCount);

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
        var checks = new List<CheckResult> { new("Solid bodies", "1", Fmt(measured.BodyCount), measured.BodyCount == 1) };
        if (expected.VolumeMm3 is { } volume)
        {
            checks.Add(new("Volume (mm³)", Fmt(volume), Fmt(measured.VolumeMm3),
                Math.Abs(measured.VolumeMm3 - volume) <= VolumeRelativeTolerance * Math.Max(1, Math.Abs(volume))));
        }

        checks.AddRange(
        [
            Length("Z min (mm)", e.MinZ, m.MinZ),
            Length("Z max (mm)", e.MaxZ, m.MaxZ),
            Length("X min (mm)", e.MinX, m.MinX),
            Length("X max (mm)", e.MaxX, m.MaxX),
            Length("Y min (mm)", e.MinY, m.MinY),
            Length("Y max (mm)", e.MaxY, m.MaxY),
        ]);
        return checks;
    }

    private static CheckResult Length(string name, double expected, double actual) =>
        new(name, Fmt(expected), Fmt(actual), Math.Abs(actual - expected) <= LengthToleranceMm);

    private static string Fmt(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
}
