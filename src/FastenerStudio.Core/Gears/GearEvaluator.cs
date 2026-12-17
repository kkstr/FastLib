using System.Globalization;

namespace FastenerStudio.Core.Gears;

/// <param name="TypeId">A <see cref="GearType.Id"/>.</param>
/// <param name="Values">By <see cref="GearField.Key"/>; any left out take the field's default.</param>
/// <param name="Material">A <see cref="GearMaterial.Id"/> or a CAD library material's name; null = the type's first.</param>
public sealed record GearRequest(string TypeId, IReadOnlyDictionary<string, double>? Values = null, string? Material = null);

/// <summary>The sizes worked out from the request, mm and radians. What a kind of gear has no use for is 0.</summary>
public sealed record GearSizes
{
    public double PitchRadius { get; init; }
    public double BaseRadius { get; init; }
    public double TipRadius { get; init; }
    public double RootRadius { get; init; }

    /// <summary>The outside of the blank: the tips, the rim of a ring gear or the rim of a worm wheel.</summary>
    public double OutsideRadius { get; init; }

    /// <summary>Helix angle of the teeth from the axis (lead angle for a worm wheel).</summary>
    public double Helix { get; init; }

    /// <summary>Turn of the teeth from one face to the other, positive for right hand.</summary>
    public double Twist { get; init; }

    /// <summary>Axial advance of a worm's thread per turn.</summary>
    public double Lead { get; init; }
    public double LeadAngle { get; init; }

    /// <summary>Between a worm and its wheel.</summary>
    public double CentreDistance { get; init; }

    /// <summary>Radius of a worm wheel's throat, about the worm's axis.</summary>
    public double ThroatRadius { get; init; }

    /// <summary>The teeth; null for a rack.</summary>
    public ToothForm? Form { get; init; }
}

/// <summary>Everything about one gear: what to show, what to build, what to write into the part.</summary>
public sealed record GearEvaluation
{
    public IReadOnlyList<string> Problems { get; init; } = [];
    public bool IsValid => Problems.Count == 0;

    /// <summary>Unusual choices; never blocks a build.</summary>
    public IReadOnlyList<string> Deviations { get; init; } = [];
    public GearType? Type { get; init; }
    public IReadOnlyDictionary<string, double> Values { get; init; } = new Dictionary<string, double>();
    public GearSizes Sizes { get; init; } = new();
    public string Designation { get; init; } = "";
    public string Standard { get; init; } = "";
    public string FileStem { get; init; } = "";
    public string Description { get; init; } = "";

    /// <summary>The CAD library material.</summary>
    public string Material { get; init; } = "";
    public string MaterialLabel { get; init; } = "";

    /// <summary>Worked out from the request, for the page and the drawing's table.</summary>
    public IReadOnlyList<(string Label, string Value)> Data { get; init; } = [];
    public IReadOnlyDictionary<string, string> Properties { get; init; } = new Dictionary<string, string>();

    public double this[string key] => Values.TryGetValue(key, out var v) ? v : 0;
}

/// <summary>Validation, sizes, naming and properties for the Gears tab.</summary>
public static class GearEvaluator
{
    private const double Addendum = 1;      // in modules, ISO 53
    private const double Dedendum = 1.25;
    private const double WormDedendum = 1.2; // clearance 0.2 m
    private const string Representative = "Representative (flanks are not exact involutes)";

    public static GearEvaluation Evaluate(GearRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        static GearEvaluation Fail(string problem) => new() { Problems = [problem] };

        if (GearData.Find(request.TypeId) is not { } type)
        {
            return Fail($"Unknown type '{request.TypeId}'.");
        }

        // One of the gear's own materials, or else the CAD library name of any other
        var asked = request.Material?.Trim();
        if (asked?.Length > MaterialNames.Longest)
        {
            return Fail("That material name is too long.");
        }

        var material = string.IsNullOrEmpty(asked) ? type.Materials[0]
            : type.Materials.FirstOrDefault(m => m.Id == asked || m.CadName.Equals(asked, StringComparison.OrdinalIgnoreCase))
            ?? new GearMaterial(MaterialNames.Tag(asked), asked, asked);

        var values = type.Fields.ToDictionary(f => f.Key,
            f => request.Values?.TryGetValue(f.Key, out var v) == true ? v : f.Default);
        double V(string key) => values.TryGetValue(key, out var v) ? v : 0;

        var problems = new List<string>();
        foreach (var field in type.Fields)
        {
            var v = values[field.Key];
            if (!double.IsFinite(v) || v < 0 && field.Key != "hand" || v > 5000)
            {
                problems.Add($"{field.Label} must be a number from 0 to 5000.");
            }
            else if (field.Choices is { } choices && !choices.Any(c => Math.Abs(c.Value - v) < 1e-9))
            {
                problems.Add($"{field.Label}: {N(v)} is not one of the choices.");
            }
            else if (field.Key is "teeth" or "starts" && Math.Abs(v - Math.Round(v)) > 1e-9)
            {
                problems.Add($"{field.Label} must be a whole number.");
            }
        }

        var m = V("module");
        if (problems.Count == 0 && m is < 0.2 or > 50)
        {
            problems.Add("The module must be from 0.2 to 50 mm.");
        }

        var sizes = new GearSizes();
        if (problems.Count == 0)
        {
            sizes = type.Kind switch
            {
                GearKind.Spur or GearKind.Helical => External(type.Kind, V, problems),
                GearKind.Internal => Ring(V, problems),
                GearKind.Rack => Rack(V, problems),
                GearKind.Worm => Worm(V, problems),
                _ => Wheel(V, problems),
            };
        }

        if (problems.Count > 0)
        {
            return new GearEvaluation { Problems = problems, Type = type, Values = values };
        }

        var right = V("hand") >= 0;
        var z = (int)V("teeth");
        var starts = (int)V("starts");
        var (head, stemBody, description) = type.Kind switch
        {
            GearKind.Spur => ("Spur gear", $"SPUR_M{N(m)}_Z{z}_B{N(V("width"))}", $"SPUR GEAR M{N(m)} Z{z}"),
            GearKind.Helical => ("Helical gear", $"HELICAL_M{N(m)}_Z{z}_B{N(V("width"))}_H{N(V("helixAngle"))}{(right ? "R" : "L")}",
                $"HELICAL GEAR M{N(m)} Z{z} {(right ? "RH" : "LH")}"),
            GearKind.Internal => ("Internal gear", $"RING_M{N(m)}_Z{z}_B{N(V("width"))}_OD{N(2 * sizes.OutsideRadius)}", $"RING GEAR M{N(m)} Z{z}"),
            GearKind.Rack => ("Gear rack", $"RACK_M{N(m)}_L{N(V("length"))}_B{N(V("width"))}_H{N(V("height"))}", $"GEAR RACK M{N(m)} x {N(V("length"))}"),
            GearKind.Worm => ("Worm", $"WORM_M{N(m)}_S{starts}_D{N(V("diameter"))}_L{N(V("length"))}_{(right ? "R" : "L")}",
                $"WORM M{N(m)} {starts} START {(right ? "RH" : "LH")}"),
            _ => ("Worm wheel", $"WHEEL_M{N(m)}_Z{z}_S{starts}_D{N(V("diameter"))}_B{N(V("width"))}_{(right ? "R" : "L")}",
                $"WORM WHEEL M{N(m)} Z{z} {(right ? "RH" : "LH")}"),
        };
        var angle = V("pressureAngle");
        var stem = stemBody
            + (Math.Abs(angle - 20) > 1e-9 ? "_PA" + N(angle) : "")
            + (V("bore") > 0 ? "_BORE" + N(V("bore")) : "")
            + (V("hubDiameter") > 0 ? $"_HUB{N(V("hubDiameter"))}x{N(V("hubLength"))}" : "")
            + (material != type.Materials[0] ? "_" + material.Id.ToUpperInvariant() : "");
        var designation = head + " - " + stem.Replace('_', ' ');
        var standard = type.Kind is GearKind.Worm or GearKind.Wheel ? "the axial module (ZA) worm form" : "ISO 53 basic rack proportions";
        var data = Data(type.Kind, V, sizes);

        var properties = new Dictionary<string, string>
        {
            ["Description"] = description,
            ["Standard"] = standard,
            ["Designation"] = designation,
            ["Type"] = type.Label,
        };
        foreach (var (label, value) in data)
        {
            properties[label] = value;
        }

        properties["Tooth form"] = type.Kind == GearKind.Rack ? "Straight flanks" : Representative;
        properties["Material grade"] = material.Label;
        properties["PartNo"] = stem;

        return new GearEvaluation
        {
            Deviations = Deviations(type, V, sizes),
            Type = type,
            Values = values,
            Sizes = sizes,
            Designation = designation,
            Standard = standard,
            FileStem = stem,
            Description = description,
            Material = material.CadName,
            MaterialLabel = material.Label,
            Data = data,
            Properties = properties,
        };
    }

    private static double Radians(double degrees) => degrees * Math.PI / 180;

    /// <summary>Teeth, width, bore and hub of a spur or helical gear. A helical gear's module and pressure
    /// angle are the normal ones: across the gear they grow by the helix.</summary>
    private static GearSizes External(GearKind kind, Func<string, double> v, List<string> problems)
    {
        var (m, z, width) = (v("module"), (int)v("teeth"), v("width"));
        var helix = kind == GearKind.Helical ? Radians(v("helixAngle")) : 0;
        if (z is < 6 or > 200)
        {
            problems.Add("The number of teeth must be from 6 to 200.");
        }

        if (kind == GearKind.Helical && v("helixAngle") is < 1 or > 45)
        {
            problems.Add("The helix angle must be from 1° to 45° (use a spur gear for straight teeth).");
        }

        if (width <= 0)
        {
            problems.Add("The face width must be over 0.");
        }

        if (problems.Count > 0)
        {
            return new GearSizes();
        }

        var pitch = m * z / Math.Cos(helix) / 2;
        var pressure = Math.Atan(Math.Tan(Radians(v("pressureAngle"))) / Math.Cos(helix));
        var (tip, root) = (pitch + (Addendum * m), pitch - (Dedendum * m));
        var form = ToothForm.Involute(z, pitch, pressure, root, tip);
        var twist = width * Math.Tan(helix) / pitch * (v("hand") < 0 ? -1 : 1);
        CheckTeeth(form, m, problems);
        if (Math.Abs(twist) > 2 * Math.PI)
        {
            problems.Add("The teeth would wind more than a full turn: narrow the face or reduce the helix angle.");
        }

        CheckBoreAndHub(v, m, root, tip, problems);
        return new GearSizes
        {
            PitchRadius = pitch,
            BaseRadius = pitch * Math.Cos(pressure),
            TipRadius = tip,
            RootRadius = root,
            OutsideRadius = tip,
            Helix = helix,
            Twist = twist,
            Form = form,
        };
    }

    private static void CheckTeeth(ToothForm form, double m, List<string> problems)
    {
        if (form.HalfAngle(form.Tip) * 2 * form.Tip < 0.1 * m)
        {
            problems.Add("The teeth would come to a point: use more teeth or a smaller pressure angle.");
        }

        if (2 * form.HalfAngle(form.FlankFrom) > 0.98 * form.Pitch)
        {
            problems.Add("The teeth leave no space between them at the root: use more teeth or a smaller pressure angle.");
        }
    }

    private static void CheckBoreAndHub(Func<string, double> v, double m, double root, double tip, List<string> problems)
    {
        var (bore, hub, length) = (v("bore"), v("hubDiameter"), v("hubLength"));
        if (bore / 2 > root - (0.5 * m))
        {
            problems.Add($"The bore is too big: keep it under {N(Math.Floor(2 * (root - (0.5 * m)) * 10) / 10)} mm.");
        }

        if ((hub > 0) != (length > 0))
        {
            problems.Add("A hub needs both a diameter and a length (or neither).");
        }
        else if (hub > 0 && (hub <= bore || hub / 2 >= tip))
        {
            problems.Add("The hub must be bigger than the bore and smaller than the outside of the gear.");
        }
    }

    private static GearSizes Ring(Func<string, double> v, List<string> problems)
    {
        var (m, z, width, rim) = (v("module"), (int)v("teeth"), v("width"), v("rim"));
        if (z is < 20 or > 200)
        {
            problems.Add("The number of teeth must be from 20 to 200.");
        }

        if (width <= 0)
        {
            problems.Add("The face width must be over 0.");
        }

        if (rim < 0.5 * m)
        {
            problems.Add("The rim must be at least half a module thick.");
        }

        if (problems.Count > 0)
        {
            return new GearSizes();
        }

        // The spaces of a ring gear have the shape of a gear's teeth; the roots are outside the pitch circle
        var pitch = m * z / 2;
        var pressure = Radians(v("pressureAngle"));
        var (inner, root) = (pitch - (Addendum * m), pitch + (Dedendum * m));
        var baseRadius = pitch * Math.Cos(pressure);
        var space = ToothForm.Involute(z, pitch, pressure, inner, root);
        if (space.HalfAngle(root) <= 0)
        {
            problems.Add("The spaces would come to a point at the root: use more teeth or a smaller pressure angle.");
        }

        if (2 * space.HalfAngle(Math.Max(inner, space.FlankFrom)) > 0.98 * space.Pitch)
        {
            problems.Add("The ring's teeth would come to a point: use more teeth or a smaller pressure angle.");
        }

        return new GearSizes
        {
            PitchRadius = pitch,
            BaseRadius = baseRadius,
            TipRadius = inner,
            RootRadius = root,
            OutsideRadius = root + rim,
            Form = space,
        };
    }

    private static GearSizes Rack(Func<string, double> v, List<string> problems)
    {
        var (m, length, width, height) = (v("module"), v("length"), v("width"), v("height"));
        if (width <= 0)
        {
            problems.Add("The face width must be over 0.");
        }

        if (length < Math.PI * m)
        {
            problems.Add($"The rack must be at least one tooth pitch long ({N(Math.PI * m)} mm).");
        }
        else if (length / (Math.PI * m) > 500)
        {
            problems.Add("The rack would have more than 500 teeth.");
        }

        if (height < 2.75 * m)
        {
            problems.Add($"The height must be at least {N(2.75 * m)} mm (the teeth and half a module of back).");
        }

        return new GearSizes();
    }

    private static GearSizes Worm(Func<string, double> v, List<string> problems)
    {
        var (m, starts, diameter, length, bore) = (v("module"), (int)v("starts"), v("diameter"), v("length"), v("bore"));
        var pitch = diameter / 2;
        var root = pitch - (WormDedendum * m);
        if (root < Math.Max(bore / 2, 0) + (0.5 * m))
        {
            problems.Add($"The pitch diameter is too small: it needs at least {N(Math.Ceiling(((bore / 2) + (1.7 * m)) * 20) / 10)} mm for this module and bore.");
        }

        var lead = Math.PI * m * starts;
        if (length < lead)
        {
            problems.Add($"The threaded length must be at least one lead ({N(lead)} mm).");
        }
        else if (length > 30 * lead)
        {
            problems.Add("The thread would wind more than 30 turns.");
        }

        if (problems.Count > 0)
        {
            return new GearSizes();
        }

        var tip = pitch + (Addendum * m);
        var form = ToothForm.Worm(starts, m, pitch, Radians(v("pressureAngle")), root, tip);
        return new GearSizes
        {
            PitchRadius = pitch,
            TipRadius = tip,
            RootRadius = root,
            OutsideRadius = tip,
            Lead = lead,
            LeadAngle = Math.Atan(lead / (Math.PI * diameter)),
            Twist = 2 * Math.PI * length / lead * (v("hand") < 0 ? -1 : 1),
            Form = form,
        };
    }

    private static GearSizes Wheel(Func<string, double> v, List<string> problems)
    {
        var (m, z, starts, diameter, width) = (v("module"), (int)v("teeth"), (int)v("starts"), v("diameter"), v("width"));
        if (z is < 17 or > 200)
        {
            problems.Add("The number of teeth must be from 17 to 200.");
        }

        if (width <= 0)
        {
            problems.Add("The face width must be over 0.");
        }

        if (diameter < 3.4 * m)
        {
            problems.Add($"The worm's pitch diameter must be at least {N(3.4 * m)} mm for this module.");
        }

        if (problems.Count > 0)
        {
            return new GearSizes();
        }

        var (pitch, worm) = (m * z / 2, diameter / 2);
        var pressure = Radians(v("pressureAngle"));
        var (throatTip, root) = (pitch + (Addendum * m), pitch - (WormDedendum * m));

        // The rim stands a little above the throat, as far out as the teeth keep a land
        var outside = pitch + (1.5 * m);
        var probe = ToothForm.Involute(z, pitch, pressure, root, outside);
        while (outside > throatTip && probe.HalfAngle(outside) * 2 * outside < 0.2 * m)
        {
            outside -= 0.01 * m;
        }

        var form = ToothForm.Involute(z, pitch, pressure, root, outside);
        CheckTeeth(form, m, problems);
        var lead = Math.PI * m * starts;
        var leadAngle = Math.Atan(lead / (Math.PI * diameter));
        var twist = width * Math.Tan(leadAngle) / pitch * (v("hand") < 0 ? -1 : 1);
        CheckBoreAndHub(v, m, root, outside, problems);
        return new GearSizes
        {
            PitchRadius = pitch,
            BaseRadius = pitch * Math.Cos(pressure),
            TipRadius = throatTip,
            RootRadius = root,
            OutsideRadius = outside,
            Helix = leadAngle,
            Twist = twist,
            Lead = lead,
            LeadAngle = leadAngle,
            CentreDistance = worm + pitch,
            ThroatRadius = worm - (Addendum * m),
            Form = form,
        };
    }

    private static List<(string Label, string Value)> Data(GearKind kind, Func<string, double> v, GearSizes s)
    {
        var m = v("module");
        var rows = new List<(string, string)>();
        void Row(string label, string value) => rows.Add((label, value));
        void Length(string label, double mm) => Row(label, N(mm));
        var hand = v("hand") < 0 ? "Left" : "Right";
        var degrees = 180 / Math.PI;

        Length("Module", m);
        if (kind is GearKind.Spur or GearKind.Helical or GearKind.Internal or GearKind.Wheel)
        {
            Row("Teeth", N(v("teeth")));
        }

        if (kind is GearKind.Worm or GearKind.Wheel)
        {
            Row("Worm starts", N(v("starts")));
        }

        Row("Pressure angle", N(v("pressureAngle")) + "°");
        if (kind == GearKind.Helical)
        {
            Row("Helix angle", N(v("helixAngle")) + "°");
            Row("Hand", hand);
            Length("Transverse module", m / Math.Cos(s.Helix));
        }

        switch (kind)
        {
            case GearKind.Rack:
                Length("Tooth pitch", Math.PI * m);
                Row("Teeth", N(Math.Floor(v("length") / (Math.PI * m))));
                Length("Tooth depth", 2.25 * m);
                Length("Back to pitch line", v("height") - m);
                break;
            case GearKind.Worm:
                Row("Hand", hand);
                Length("Pitch diameter", 2 * s.PitchRadius);
                Length("Outside diameter", 2 * s.TipRadius);
                Length("Root diameter", 2 * s.RootRadius);
                Length("Axial pitch", Math.PI * m);
                Length("Lead", s.Lead);
                Row("Lead angle", N(s.LeadAngle * degrees) + "°");
                Length("Tooth depth", s.TipRadius - s.RootRadius);
                break;
            default:
                if (kind == GearKind.Wheel)
                {
                    Row("Hand", hand);
                    Row("Lead angle", N(s.LeadAngle * degrees) + "°");
                    Length("Centre distance", s.CentreDistance);
                }

                Length("Pitch diameter", 2 * s.PitchRadius);
                Length(kind == GearKind.Internal ? "Tip (inside) diameter" : kind == GearKind.Wheel ? "Throat diameter" : "Outside diameter", 2 * s.TipRadius);
                Length("Root diameter", 2 * s.RootRadius);
                if (kind is GearKind.Wheel or GearKind.Internal)
                {
                    Length("Outside diameter", 2 * s.OutsideRadius);
                }

                Length("Base diameter", 2 * s.BaseRadius);
                Length("Circular pitch", 2 * Math.PI * s.PitchRadius / v("teeth"));
                Length("Tooth depth", Math.Abs(s.TipRadius - s.RootRadius));
                break;
        }

        return rows;
    }

    private static List<string> Deviations(GearType type, Func<string, double> v, GearSizes s)
    {
        var deviations = new List<string>();
        var m = v("module");
        if (!GearData.CommonModules.Any(c => Math.Abs(c - m) < 1e-9))
        {
            deviations.Add($"Module {N(m)} is not one of the usual sizes (ISO 54): tooling may not be stocked.");
        }

        var angle = v("pressureAngle");
        if (Math.Abs(angle - 20) > 1e-9)
        {
            deviations.Add($"Pressure angle is {N(angle)}°; the usual is 20°. It only meshes with gears of the same.");
        }

        if (type.Kind is GearKind.Spur or GearKind.Helical)
        {
            var across = Math.Atan(Math.Tan(Radians(angle)) / Math.Cos(s.Helix));
            var smallest = (int)Math.Ceiling((2 * Math.Cos(s.Helix) / Math.Pow(Math.Sin(across), 2)) - 0.2);
            if (v("teeth") < smallest)
            {
                deviations.Add($"Under {smallest} teeth a cut gear is undercut at the root unless it is profile shifted; this shape has neither.");
            }
        }

        if (type.Kind == GearKind.Wheel && v("width") > 0.75 * (v("diameter") + (2 * m)))
        {
            deviations.Add("The wheel is wider than about 0.75 of the worm's outside diameter; the extra width does not mesh.");
        }

        if (type.Kind == GearKind.Rack)
        {
            var spare = v("length") - (Math.Floor(v("length") / (Math.PI * m)) * Math.PI * m);
            if (spare > 0.01)
            {
                deviations.Add($"The length is not a whole number of tooth pitches: {N(spare / 2)} mm of plain bar is left at each end, so racks can't be butted.");
            }
        }

        return deviations;
    }

    internal static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
