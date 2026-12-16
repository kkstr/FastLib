namespace FastenerStudio.Core.Fasteners;

/// <summary>
/// Rules for socket head cap (ISO 4762), countersunk (ISO 10642) and button head (ISO 7380-1 / -2) screws,
/// ported from FastenerGenerator.bas. Pitches, lengths, thread and naming rules are shared with
/// <see cref="HexFasteners"/>.
/// </summary>
public static class SocketScrews
{
    public static FastenerEvaluation Evaluate(FastenerRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var type = FastenerTypes.Find(request.TypeId);
        if (type is not { IsSocketScrew: true })
        {
            return HexFasteners.Invalid($"Unknown socket screw type '{request.TypeId}'.");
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

        var head = FastenerTypes.SocketHead(type, size)!;
        var countersunk = type.Family == FastenerFamily.Countersunk;
        var collared = head.CollarDiameter > 0;
        var dk = Override(DimensionKeys.HeadDiameter) ?? head.HeadDiameter;
        // 90 degree countersunk head: the height follows the diameter
        var k = countersunk ? (dk - size.D) / 2 : Override(DimensionKeys.SocketHeadHeight) ?? head.HeadHeight;
        var s = Override(DimensionKeys.SocketAcrossFlats) ?? head.SocketAcrossFlats;
        var t = Override(DimensionKeys.SocketDepth) ?? head.SocketDepth;
        var dc = collared ? Override(DimensionKeys.FlangeDiameter) ?? head.CollarDiameter : 0;
        var c = collared ? Override(DimensionKeys.FlangeThickness) ?? head.CollarThickness : 0;

        var shank = countersunk ? length - k : length;
        var autoThread = HexFasteners.AutoThreadLength(type, size.D, pitch, shank);
        var threadOverride = Override(DimensionKeys.ThreadLength) is { } th && Math.Abs(th - autoThread) > 1e-4 ? th : (double?)null;
        var threadLength = threadOverride is { } tl ? HexFasteners.ClampThread(tl, pitch, shank) : autoThread;

        var autoTip = HexFasteners.AutoTipChamfer(size.D, pitch);
        var tipOverride = Override(DimensionKeys.TipChamfer) is { } tc && Math.Abs(tc - autoTip) > 1e-4 ? tc : (double?)null;
        var tip = tipOverride ?? autoTip;

        var spec = new SocketScrewSpec(type, size, pitch, length, dk, k, s, t, dc, c, threadLength, tip, grade, material,
            request.ThreadMode, request.LeftHand, request.TipChamfer, request.HeadChamfer);

        var isCustom = !HexFasteners.IsStandardPitch(type, size, pitch)
            || HexFasteners.Differs(dk, head.HeadDiameter) || HexFasteners.Differs(k, head.HeadHeight)
            || HexFasteners.Differs(s, head.SocketAcrossFlats) || HexFasteners.Differs(t, head.SocketDepth)
            || HexFasteners.Differs(dc, head.CollarDiameter) || HexFasteners.Differs(c, head.CollarThickness)
            || threadOverride is not null || tipOverride is not null;

        var dimensions = new List<DimensionValue>
        {
            new(DimensionKeys.HeadDiameter, "Head diameter dk (mm)", dk, head.HeadDiameter, true),
        };
        if (!countersunk)
        {
            dimensions.Add(new(DimensionKeys.SocketHeadHeight, "Head height k (mm)", k, head.HeadHeight, true));
        }

        dimensions.Add(new(DimensionKeys.SocketAcrossFlats, "Hex socket size s (mm)", s, head.SocketAcrossFlats, true));
        dimensions.Add(new(DimensionKeys.SocketDepth, "Socket depth t (mm)", t, head.SocketDepth, true));
        if (collared)
        {
            dimensions.Add(new(DimensionKeys.FlangeDiameter, "Collar diameter (mm)", dc, head.CollarDiameter, true));
            dimensions.Add(new(DimensionKeys.FlangeThickness, "Collar height (mm)", c, head.CollarThickness, true));
        }

        dimensions.Add(new(DimensionKeys.ThreadLength, "Thread length from tip (mm)", threadLength, autoThread, request.ThreadMode != ThreadMode.None));
        dimensions.Add(new(DimensionKeys.TipChamfer, "Tip chamfer, 45 deg (mm)", tip, autoTip, request.TipChamfer));

        return new FastenerEvaluation(Validate(spec), null, HexFasteners.StandardName(spec), HexFasteners.FileStem(spec, isCustom),
            HexFasteners.Description(spec, isCustom), isCustom, dimensions, HexFasteners.Properties(spec, isCustom), spec);
    }

    /// <summary>All problems that stop a build.</summary>
    public static IReadOnlyList<string> Validate(SocketScrewSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var problems = HexFasteners.ValidateShank(spec);
        var d = spec.D;
        var socketCorner = spec.SocketAcrossFlats / Math.Sqrt(3);
        if (spec.HeadDiameter <= d)
        {
            problems.Add("Head diameter must be larger than the screw diameter.");
        }

        if (spec.SocketDepth >= spec.HeadHeight)
        {
            problems.Add("Socket depth must be less than the head height.");
        }

        if (socketCorner >= spec.HeadDiameter / 2 * 0.9)
        {
            problems.Add("Socket is too big for the head.");
        }

        if (spec.IsCountersunk)
        {
            if (spec.Length <= spec.HeadHeight + (2 * spec.Pitch))
            {
                problems.Add($"Countersunk length is overall - it must be well over the head height ({HexFasteners.Fmt(spec.HeadHeight)} mm).");
            }

            // Not in the macro: the socket floor must stay inside the cone.
            if (socketCorner >= (d / 2) + spec.HeadHeight - spec.SocketDepth)
            {
                problems.Add("Socket breaks out through the countersink: make it smaller or shallower.");
            }
        }

        if (spec.HasCollar)
        {
            if (spec.CollarDiameter <= spec.HeadDiameter)
            {
                problems.Add("Collar diameter must be larger than the head.");
            }

            if (spec.CollarThickness >= spec.HeadHeight * 0.5)
            {
                problems.Add("Collar is too thick for the head height.");
            }
        }

        if (spec.HasHeadFinish && 0.7 * spec.SocketAcrossFlats >= (spec.HeadDiameter / 2) - (0.08 * spec.HeadDiameter))
        {
            problems.Add("Socket is too big for the head finish (socket chamfer + round).");
        }

        return problems;
    }
}
