using System.Globalization;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Cad;

/// <summary>What happened when a saved profile was inserted as a structural member in a scratch part.</summary>
/// <param name="VolumeMm3">Volume of the member, when one was made.</param>
/// <param name="Problem">Why no member was made, or null.</param>
public sealed record CadMemberTest(double? VolumeMm3, string? Problem)
{
    /// <summary>Length of the test member.</summary>
    public const double LengthMm = 100;

    /// <summary>The check against the profile's area: the member must be a solid of area x length.</summary>
    public CheckResult Check(ExpectedSketch expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var volume = expected.AreaMm2 * LengthMm;
        var pass = Problem is null && VolumeMm3 is { } v && Math.Abs(v - volume) <= GeometryCheck.VolumeRelativeTolerance * volume;
        return new CheckResult("Structural member volume (mm³)", Format(volume),
            Problem ?? (VolumeMm3 is { } measured ? Format(measured) : "no solid body"), pass);
    }

    private static string Format(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
}
