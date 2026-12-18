using System.Globalization;
using FastenerStudio.Core.Fasteners;

namespace FastenerStudio.Core.Tools;

/// <summary>A property class of ISO 898-1 (steel screws), in MPa.</summary>
public sealed record PropertyClass(string Id, double MinTensile, double Proof, double TestStress, string Note);

public sealed record JointRequest(
    string? Size,
    double? Pitch,
    string? ClassId,
    /// <summary>"nut" (a through bolt) or "tapped" (a screw into a tapped hole).</summary>
    string? Kind,
    double Grip,
    bool WasherUnderHead,
    bool WasherUnderNut,
    /// <summary>For a tapped hole: "steel", "castiron" or "aluminium".</summary>
    string? Material,
    /// <summary>Share of the test load the screw is tightened to, 0 to 1.</summary>
    double Utilisation,
    /// <summary>The nut factor K in T = K F d.</summary>
    double K);

public sealed record JointLine(string Label, string Value);

/// <summary>One layer of the joint, from under the head down: kind is head-washer, plates, nut-washer, nut, protrusion or hole.</summary>
public sealed record StackPart(string Kind, string Label, double Thickness);

public sealed record JointResult(
    bool IsValid,
    IReadOnlyList<string> Problems,
    string Size,
    double Pitch,
    double StressArea,
    double TestLoad,
    double Preload,
    double Torque,
    double RequiredLength,
    double? StandardLength,
    double Engagement,
    IReadOnlyList<JointLine> Lines,
    IReadOnlyList<StackPart> Stack,
    IReadOnlyList<string> Warnings);

/// <summary>
/// What a bolted joint needs: the screw's stress area, the load it is tightened to, the torque for it, and how long
/// a screw it takes. The stress area follows ISO 898-1 (from the pitch and minor diameters); the property class
/// figures are those of ISO 898-1 as tabulated by T R Fastenings (check against your copy). The nut factor, the
/// share of the test load, the length rules and the engagement lengths are common practice, not figures of a
/// standard, and are said so on the page.
/// </summary>
public static class JointCheck
{
    public static IReadOnlyList<PropertyClass> Classes { get; } =
    [
        new("4.6", 400, 240, 225, "Yield stress given, not a proof stress."),
        new("4.8", 420, 340, 310, "Yield stress given, not a proof stress."),
        new("5.6", 500, 300, 280, "Yield stress given, not a proof stress."),
        new("5.8", 520, 420, 380, "Yield stress given, not a proof stress."),
        new("6.8", 600, 480, 440, "Yield stress given, not a proof stress."),
        new("8.8", 800, 640, 580, "Up to M16."),
        new("8.8 (over M16)", 830, 660, 600, "Over M16."),
        new("10.9", 1040, 940, 830, ""),
        new("12.9", 1220, 1100, 970, ""),
    ];

    public static IReadOnlyList<(string Id, string Label, double Factor)> TappedMaterials { get; } =
    [
        ("steel", "Steel", 1.0),
        ("castiron", "Cast iron", 1.5),
        ("aluminium", "Aluminium", 2.0),
    ];

    public static IReadOnlyList<(string Label, double K)> FrictionPresets { get; } =
    [
        ("Plain, as supplied (typical)", 0.2),
        ("Lightly oiled (typical)", 0.15),
        ("Anti-seize or MoS2 (typical)", 0.12),
    ];

    /// <summary>Tensile stress area (mm²): the circle through the mean of the pitch and minor diameters.</summary>
    public static double StressArea(double d, double pitch)
    {
        var d2 = d - (0.6495190528 * pitch);
        var d3 = d - (1.2268698 * pitch);
        var mean = (d2 + d3) / 2;
        return Math.PI / 4 * mean * mean;
    }

    public static JointResult Evaluate(JointRequest request)
    {
        var problems = new List<string>();
        var metric = request.Size is null ? null : MetricData.Find(request.Size);
        if (metric is null)
        {
            problems.Add("Pick a thread size.");
        }

        var cls = Classes.FirstOrDefault(c => c.Id == request.ClassId);
        if (cls is null)
        {
            problems.Add("Pick a property class.");
        }

        if (request.Kind is not ("nut" or "tapped"))
        {
            problems.Add("Pick a through bolt with a nut, or a tapped hole.");
        }

        if (!(request.Grip > 0 && request.Grip <= 1000))
        {
            problems.Add("The thickness of the clamped parts has to be over 0 and up to 1000 mm.");
        }

        if (!(request.Utilisation is > 0 and <= 1))
        {
            problems.Add("The share of the test load has to be over 0 and at most 100 %.");
        }

        if (!(request.K is > 0 and <= 1))
        {
            problems.Add("The nut factor K has to be over 0 and at most 1.");
        }

        var factor = TappedMaterials.FirstOrDefault(m => m.Id == request.Material);
        if (request.Kind == "tapped" && factor.Id is null)
        {
            problems.Add("Pick the material of the tapped hole.");
        }

        if (problems.Count > 0 || metric is null || cls is null)
        {
            return new JointResult(false, problems, request.Size ?? "", 0, 0, 0, 0, 0, 0, null, 0, [], [], []);
        }

        var pitch = request.Pitch ?? metric.CoarsePitch;
        var warnings = new List<string>();
        if (Math.Abs(pitch - metric.CoarsePitch) > 1e-9 && !MetricData.FinePitches(metric.Label).Contains(pitch))
        {
            warnings.Add($"Pitch {pitch.ToString("0.##", CultureInfo.InvariantCulture)} isn’t a standard one for {metric.Label}.");
        }

        if (cls.Id == "8.8 (over M16)" && metric.D <= 16)
        {
            warnings.Add("This class is for sizes over M16.");
        }

        if (cls.Id == "8.8" && metric.D > 16)
        {
            warnings.Add("This 8.8 figure is for sizes up to M16: use “8.8 (over M16)”.");
        }

        var area = StressArea(metric.D, pitch);
        var testLoad = cls.TestStress * area; // N, as MPa x mm²
        var preload = testLoad * request.Utilisation;
        var torque = request.K * preload * metric.D / 1000; // N·m
        if (request.Utilisation > 0.9)
        {
            warnings.Add("Over 90 % of the test load leaves little margin: the screw may yield when tightened.");
        }

        var index = MetricData.IndexOf(metric);
        var washer = MetricData.W89H[index] ?? 0;
        var heads = request.WasherUnderHead ? washer : 0;
        double required;
        double engagement = 0;
        var lines = new List<JointLine>
        {
            new("Clamped thickness", $"{Fmt(request.Grip)} mm"),
        };
        var stack = new List<StackPart>();
        if (request.WasherUnderHead)
        {
            lines.Add(new("Washer, head (ISO 7089)", $"{Fmt(washer)} mm"));
            stack.Add(new StackPart("washer", "Washer", washer));
        }

        stack.Add(new StackPart("plates", "Clamped parts", request.Grip));

        if (request.Kind == "nut")
        {
            var nut = MetricData.NutM[index] ?? 0;
            var underNut = request.WasherUnderNut ? washer : 0;
            if (request.WasherUnderNut)
            {
                lines.Add(new("Washer, nut (ISO 7089)", $"{Fmt(washer)} mm"));
                stack.Add(new StackPart("washer", "Washer", washer));
            }

            stack.Add(new StackPart("nut", "Nut", nut));
            stack.Add(new StackPart("protrusion", "2 pitches", 2 * pitch));

            lines.Add(new("Nut (ISO 4032)", $"{Fmt(nut)} mm"));
            lines.Add(new("Beyond the nut, 2 pitches", $"{Fmt(2 * pitch)} mm"));
            required = request.Grip + heads + underNut + nut + (2 * pitch);
        }
        else
        {
            engagement = factor.Factor * metric.D;
            lines.Add(new($"Engagement, {factor.Label.ToLowerInvariant()} ({Fmt(factor.Factor)} d)", $"{Fmt(engagement)} mm"));
            stack.Add(new StackPart("hole", "Engagement", engagement));
            required = request.Grip + heads + engagement;
        }

        double? standard = MetricData.StandardLengths.Where(l => l >= required - 1e-9).Cast<double?>().FirstOrDefault();
        if (standard is null)
        {
            warnings.Add($"Longer than the longest standard length ({Fmt(MetricData.StandardLengths[^1])} mm).");
        }

        return new JointResult(true, problems, metric.Label, pitch, area, testLoad, preload, torque, required, standard, engagement, lines, stack, warnings);
    }

    private static string Fmt(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
