namespace FastenerStudio.Core.Fasteners;

/// <summary>
/// Rules for socket set screws, ISO 4026 (flat), 4027 (cone), 4028 (dog) and 4029 (cup point), ported from
/// FastenerGenerator.bas. Pitches, lengths and naming rules are shared with <see cref="HexFasteners"/>.
/// </summary>
public static class SetScrews
{
    public static FastenerEvaluation Evaluate(FastenerRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var type = FastenerTypes.Find(request.TypeId);
        if (type is not { IsSetScrew: true })
        {
            return HexFasteners.Invalid($"Unknown set screw type '{request.TypeId}'.");
        }

        var size = FastenerTypes.SizesFor(type).FirstOrDefault(s => s.Label.Equals(request.Size?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (size is null)
        {
            return HexFasteners.Invalid($"Size '{request.Size}' isn't available for {type.CoarseStandard}.");
        }

        var dims = request.Dimensions ?? new Dictionary<string, double>();
        double? Override(string key) => dims.TryGetValue(key, out var v) && double.IsFinite(v) && v > 0 ? v : null;

        var pitch = request.Pitch is > 0 ? request.Pitch.Value : size.CoarsePitch;
        var length = request.Length ?? HexFasteners.DefaultLength(type, size);
        var grade = request.Grade is { } g && type.Grades.Contains(g) ? g : type.DefaultGrade;
        var material = string.IsNullOrWhiteSpace(request.Material) ? FastenerTypes.MaterialForGrade(grade) : request.Material.Trim();

        var std = FastenerTypes.SetScrew(type, size)!;
        var point = type.Point;
        var s = Override(DimensionKeys.SocketAcrossFlats) ?? std.SocketAcrossFlats;
        var t = Override(DimensionKeys.SocketDepth) ?? std.SocketDepth;
        var dp = point is SetPoint.Flat or SetPoint.Dog ? Override(DimensionKeys.PointDiameter) ?? std.PointDiameter : 0;
        var z = point is SetPoint.Dog ? Override(DimensionKeys.DogLength) ?? std.DogLength : 0;
        var dz = point is SetPoint.Cup ? Override(DimensionKeys.CupDiameter) ?? std.CupDiameter : 0;
        // Chamfer on the socket end: the same automatic size as a screw tip, always applied.
        var chamfer = HexFasteners.AutoTipChamfer(size.D, pitch);

        var spec = new SetScrewSpec(type, size, pitch, length, s, t, dp, z, dz, chamfer, grade, material, request.ThreadMode, request.LeftHand);

        var isCustom = !HexFasteners.IsStandardPitch(type, size, pitch)
            || HexFasteners.Differs(s, std.SocketAcrossFlats) || HexFasteners.Differs(t, std.SocketDepth)
            || (dp > 0 && HexFasteners.Differs(dp, std.PointDiameter))
            || (z > 0 && HexFasteners.Differs(z, std.DogLength))
            || (dz > 0 && HexFasteners.Differs(dz, std.CupDiameter));

        var dimensions = new List<DimensionValue>
        {
            new(DimensionKeys.SocketAcrossFlats, "Hex socket size s (mm)", s, std.SocketAcrossFlats, true),
            new(DimensionKeys.SocketDepth, "Socket depth t (mm)", t, std.SocketDepth, true),
        };
        if (dp > 0)
        {
            dimensions.Add(new(DimensionKeys.PointDiameter, "Point diameter dp (mm)", dp, std.PointDiameter, true));
        }

        if (z > 0)
        {
            dimensions.Add(new(DimensionKeys.DogLength, "Dog point length z (mm)", z, std.DogLength, true));
        }

        if (dz > 0)
        {
            dimensions.Add(new(DimensionKeys.CupDiameter, "Cup diameter dz (mm)", dz, std.CupDiameter, true));
        }

        return new FastenerEvaluation(Validate(spec), null, HexFasteners.StandardName(spec), HexFasteners.FileStem(spec, isCustom),
            HexFasteners.Description(spec, isCustom), isCustom, dimensions, HexFasteners.Properties(spec, isCustom), spec);
    }

    /// <summary>All problems that stop a build.</summary>
    public static IReadOnlyList<string> Validate(SetScrewSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var problems = new List<string>();
        var d = spec.D;
        if (!double.IsFinite(spec.Length) || spec.Length <= 0)
        {
            problems.Add("Enter a length.");
        }

        if (!double.IsFinite(spec.Pitch) || spec.Pitch <= 0 || spec.Pitch >= d / 2)
        {
            problems.Add($"Pitch {HexFasteners.Fmt(spec.Pitch)} doesn't suit {spec.Size.Label}.");
        }

        if (spec.SocketAcrossFlats / Math.Sqrt(3) >= d / 2 * 0.9)
        {
            problems.Add("Socket is too big for the diameter.");
        }

        if (spec.Type.Point is SetPoint.Flat or SetPoint.Dog && spec.PointDiameter >= d)
        {
            problems.Add("Point diameter must be smaller than the thread.");
        }

        if (spec.Type.Point is SetPoint.Cup && spec.CupDiameter >= d)
        {
            problems.Add("Cup diameter must be smaller than the thread.");
        }

        if (spec.SocketDepth + spec.PointLength + 0.5 >= spec.Length)
        {
            problems.Add($"Too short: the socket ({HexFasteners.Fmt(spec.SocketDepth)}) and point ({HexFasteners.Fmt(spec.PointLength)}) " +
                $"don't fit in {HexFasteners.FmtLen(spec.Length)} mm.");
        }
        else if (spec.Length - spec.EndChamfer - spec.PointLength < spec.Pitch)
        {
            // Not in the macro: there would be no full-diameter thread left.
            problems.Add("Too short: the point and socket-end chamfer leave less than one pitch of thread.");
        }

        return problems;
    }
}
