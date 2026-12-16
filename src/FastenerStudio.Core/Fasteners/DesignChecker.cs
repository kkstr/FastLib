using System.Globalization;
using static FastenerStudio.Core.Fasteners.HexFasteners;

namespace FastenerStudio.Core.Fasteners;

/// <summary>
/// The warnings half of the design checker: everything that can be built but is not the standard part.
/// (What can't be built at all is in each family's Validate.) Warnings never block a build.
/// </summary>
public static class DesignChecker
{
    private const double Tolerance = 1e-4;

    /// <summary>How far past the longest standard length a part may go. Much longer and a modelled thread
    /// has thousands of turns, which can keep the CAD system busy for a very long time.</summary>
    public const double LongestFactor = 2;

    /// <summary>Why the part is too long to build, or null.</summary>
    public static string? TooLong(FastenerEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (evaluation.Spec is not ILengthSpec spec || Longest(spec) is not { } longest || spec.Length <= longest * LongestFactor)
        {
            return null;
        }

        return $"Too long: the longest standard {spec.Size.Label} is {FmtLen(longest)} mm, and this program builds up to " +
            $"{FmtLen(longest * LongestFactor)} mm.";
    }

    private static double? Longest(ILengthSpec spec) =>
        HexFasteners.Lengths(spec.Type, spec.Size) is { Count: > 0 } lengths ? lengths[^1] : null;

    public static IReadOnlyList<string> Deviations(FastenerRequest request, FastenerEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(evaluation);
        if (evaluation.Spec is not { } spec)
        {
            return [];
        }

        var found = new List<string>();
        Pitch(spec, found);
        Length(spec, evaluation.Standard, found);
        Dimensions(evaluation.Dimensions, found);

        // A thread length that doesn't fit is clamped to the shank, so it would not show above.
        if (spec is IScrewSpec screw && spec.ThreadMode != ThreadMode.None
            && request.Dimensions?.TryGetValue(DimensionKeys.ThreadLength, out var asked) == true
            && asked > 0 && Math.Abs(asked - screw.ThreadLength) > Tolerance)
        {
            found.Add($"A {Num(asked)} mm thread length doesn't fit: built with {Num(screw.ThreadLength)} mm.");
        }

        var usual = FastenerTypes.MaterialForGrade(spec.Grade);
        if (!spec.Material.Equals(usual, StringComparison.OrdinalIgnoreCase))
        {
            found.Add($"Material is {spec.Material}; grade {spec.Grade} is normally {usual}.");
        }

        LeftOff(spec, found);
        return found;
    }

    private static void Pitch(IFastenerSpec spec, List<string> found)
    {
        if (!spec.Type.HasThread || IsStandardPitch(spec.Type, spec.Size, spec.Pitch))
        {
            return;
        }

        var fine = spec.Type.FineStandard is null ? [] : MetricData.FinePitches(spec.Size.Label);
        found.Add($"Pitch {Fmt(spec.Pitch)} is not a standard pitch for {spec.Size.Label}: coarse is {Fmt(spec.Size.CoarsePitch)}" +
            (fine.Count == 0 ? "." : $", fine {string.Join(" or ", fine.Select(Fmt))}."));
    }

    private static void Length(IFastenerSpec spec, string standard, List<string> found)
    {
        if (spec is not ILengthSpec { Length: var length })
        {
            return;
        }

        var lengths = HexFasteners.Lengths(spec.Type, spec.Size);
        if (lengths.Count == 0 || lengths.Any(l => Math.Abs(l - length) < Tolerance))
        {
            return;
        }

        if (length > lengths[^1] * LongestFactor)
        {
            return; // an error, see TooLong
        }

        if (length < lengths[0] || length > lengths[^1])
        {
            found.Add($"Length {FmtLen(length)} mm is outside the range for {spec.Size.Label} {standard} " +
                $"({FmtLen(lengths[0])} to {FmtLen(lengths[^1])} mm).");
        }
        else
        {
            found.Add($"Length {FmtLen(length)} mm is not a standard length: the nearest are " +
                $"{FmtLen(lengths.Last(l => l < length))} and {FmtLen(lengths.First(l => l > length))} mm.");
        }
    }

    private static void Dimensions(IReadOnlyList<DimensionValue> dimensions, List<string> found)
    {
        foreach (var d in dimensions.Where(d => Math.Abs(d.Value - d.StandardValue) > 0.0005))
        {
            // These three are the program's own modelling values, not table figures.
            var usual = d.Key is DimensionKeys.TipChamfer or DimensionKeys.HexChamferFaceFactor or DimensionKeys.HexChamferAngle
                ? "default" : "standard";
            found.Add($"{d.Label}: {Num(d.Value)}, {usual} is {Num(d.StandardValue)}.");
        }
    }

    private static void LeftOff(IFastenerSpec spec, List<string> found)
    {
        if (spec.Type.HasThread && spec.ThreadMode == ThreadMode.None)
        {
            found.Add("No thread on the model.");
        }

        switch (spec)
        {
            case HexFastenerSpec hex:
                Note(!hex.TipChamferOn, "Tip chamfer");
                Note(!hex.HeadChamferOn, "Head chamfer");
                break;
            case SocketScrewSpec socket:
                Note(!socket.TipChamferOn, "Tip chamfer");
                Note(!socket.HeadFinishOn && socket.Type.Family == FastenerFamily.SocketHead, "Socket chamfer and head round");
                break;
            case NutSpec nut:
                Note(!nut.ChamferOn, "Face chamfering");
                Note(!nut.CountersinkOn, "Bore countersinking");
                break;
        }

        void Note(bool off, string what)
        {
            if (off)
            {
                found.Add($"{what} is left off the model.");
            }
        }
    }

    private static string Num(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
