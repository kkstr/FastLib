using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Profiles;

/// <param name="TypeKey">Catalogue type, e.g. "AU_SHS".</param>
/// <param name="Size">Size label within the type.</param>
/// <param name="Grade">Null or empty = the type's usual grade.</param>
/// <param name="Dimensions">Values that replace the catalogue's, by key, in the type's unit.</param>
/// <param name="FileName">Null or empty = the catalogue name.</param>
public sealed record ProfileRequest(string TypeKey, string Size, string? Grade = null,
    IReadOnlyDictionary<string, double>? Dimensions = null, string? FileName = null);

/// <param name="Label">With the unit, e.g. "Width B (mm)".</param>
/// <param name="Value">In use, type unit.</param>
/// <param name="StandardValue">Catalogue value, type unit.</param>
public sealed record ProfileDimension(string Key, string Label, double Value, double StandardValue);

public sealed record NamedValue(string Name, string Value);

public sealed record ProfilePreviewLoop(IReadOnlyList<PlanePoint> Points, bool Construction);

/// <summary>Everything the UI shows about one profile choice; the recipe is built from the same data.</summary>
public sealed record ProfileEvaluation
{
    public required IReadOnlyList<string> Problems { get; init; }

    public string TypeKey { get; init; } = "";

    public string Size { get; init; } = "";

    public string Unit { get; init; } = "mm";

    public string Grade { get; init; } = "";

    public IReadOnlyList<string> Grades { get; init; } = [];

    public IReadOnlyList<ProfileDimension> Dimensions { get; init; } = [];

    public bool IsCustom { get; init; }

    public string Standard { get; init; } = "";

    public string Description { get; init; } = "";

    /// <summary>File name without extension in use (the typed one, or <see cref="DefaultFileStem"/>).</summary>
    public string FileStem { get; init; } = "";

    public string DefaultFileStem { get; init; } = "";

    /// <summary>What it was called before 2026-12-25, without the type and the standard.</summary>
    public string EarlierFileStem { get; init; } = "";

    /// <summary>Folder under the profiles folder for the standard, e.g. "AS-NZS".</summary>
    public string RegionFolder { get; init; } = "";

    /// <summary>Folder for the type, under <see cref="RegionFolder"/>.</summary>
    public string TypeFolder { get; init; } = "";

    /// <summary>Material area in mm², without insulation.</summary>
    public double AreaMm2 { get; init; }

    public double? MassPerMetreKg { get; init; }

    /// <summary>Custom properties, in the order they are written.</summary>
    public IReadOnlyList<NamedValue> Properties { get; init; } = [];

    public IReadOnlyList<ProfilePreviewLoop> PreviewLoops { get; init; } = [];

    /// <summary>Pierce points: bounding-box corners and mid-sides, centroid, shear centre.</summary>
    public IReadOnlyList<PlanePoint> PiercePoints { get; init; } = [];

    [JsonIgnore]
    public ProfileOutline? Outline { get; init; }

    public bool IsValid => Problems.Count == 0;

    /// <summary>Where the profile departs from the catalogue; never blocks a build.</summary>
    public IReadOnlyList<string> Deviations { get; init; } = [];
}

/// <summary>Checks, naming and custom properties for profiles (port of the macro's ValidateSpec,
/// Description, FileStem, Mass and SecList).</summary>
public static partial class ProfileEvaluator
{
    private const double SteelDensity = 7850;
    private const double PoundsPerFootPerKilogramPerMetre = 0.671969;

    [GeneratedRegex("^[5-7]0[0-9][0-9].*-t[0-9]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AluminiumAlloy();

    public static ProfileEvaluation Evaluate(ProfileRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ProfileCatalogue.Find(request.TypeKey) is not { } type)
        {
            return new ProfileEvaluation { Problems = ["Unknown profile type."] };
        }

        if (type.Sizes.FirstOrDefault(s => s.Label == request.Size) is not { } size)
        {
            return new ProfileEvaluation { Problems = ["Choose a size."], TypeKey = type.Key, Unit = type.Unit };
        }

        // Catalogue values in the type's unit, then any replacements
        var keys = ProfileShapes.Keys(type.Shape).ToList();
        var standard = keys.Select((_, i) => i < size.Values.Count ? size.Values[i] : 0).ToArray();
        var values = keys.Select((k, i) =>
            request.Dimensions is { } d && d.TryGetValue(k, out var v) ? v : standard[i]).ToArray();
        var factor = type.UnitFactor;
        double Mm(string key)
        {
            var i = keys.IndexOf(key);
            return i < 0 ? 0 : values[i] * (key == "slope" ? 1 : factor);
        }

        var custom = keys.Where((k, i) => k != "ins" && Math.Abs(values[i] - standard[i]) * factor > 0.0005).Any();
        var grade = string.IsNullOrWhiteSpace(request.Grade) ? type.Grade : request.Grade.Trim();
        var insulation = Mm("ins") > 0 ? Fmt(Mm("ins") / factor) : null;

        var description = (type.Prefix.Length == 0 ? "" : type.Prefix + " ") + size.Label + (custom ? " (CUSTOM)" : "") +
            (insulation is null ? "" : $" + {insulation} {type.Unit} insulation");
        var changes = (custom ? "_CUSTOM" : "") + (insulation is null ? "" : "_INS" + insulation.Replace('.', 'p'));
        var catalogueStem = ProfileNames.Stem(type, size.FileName);
        var defaultStem = catalogueStem + changes;
        var typed = request.FileName?.Trim() ?? "";
        var stem = typed.Length > 0 && typed != catalogueStem ? SafeName(typed) : defaultStem;

        // Insulation is something added around a standard section, not a change to it.
        List<string> deviations =
        [
            .. keys.Select((k, i) => (Key: k, Index: i))
                .Where(x => x.Key != "ins" && Math.Abs(values[x.Index] - standard[x.Index]) * factor > 0.0005)
                .Select(x => $"{ProfileShapes.KeyLabel(type.Shape, x.Key)}: {Fmt(values[x.Index])}, catalogue is {Fmt(standard[x.Index])}" +
                    (x.Key == "slope" ? " %." : $" {type.Unit}.")),
        ];
        if (!ProfileCatalogue.Grades(type).Contains(grade))
        {
            deviations.Add($"Grade {grade} is not one listed for this profile.");
        }

        var evaluation = new ProfileEvaluation
        {
            Problems = [],
            Deviations = deviations,
            TypeKey = type.Key,
            Size = size.Label,
            Unit = type.Unit,
            Grade = grade,
            Grades = ProfileCatalogue.Grades(type),
            Dimensions = [.. keys.Select((k, i) => new ProfileDimension(k,
                ProfileShapes.KeyLabel(type.Shape, k) + (k == "slope" ? "" : $" ({type.Unit})"), values[i], standard[i]))],
            IsCustom = custom,
            Standard = custom ? $"Custom (based on {type.Standard})" : type.Standard,
            Description = description,
            FileStem = stem,
            DefaultFileStem = defaultStem,
            EarlierFileStem = size.FileName + changes,
            RegionFolder = type.RegionFolder,
            TypeFolder = SafeName(type.Folder),
        };

        var problem = Check(type.Shape, keys, values, Mm);
        if (problem is null && typed.Length > 0 && SafeName(typed) != typed)
        {
            problem = "The file name can't contain \\ / : * ? \" < > |";
        }

        if (problem is not null)
        {
            return evaluation with { Problems = [problem] };
        }

        var outline = ProfileShapes.Build(type.Shape, Mm);
        var bare = ProfileShapes.Build(type.Shape, Mm, withInsulation: false);
        var section = ProfileGeometry.Section(bare.Loops);
        if (section.Area <= 0)
        {
            return evaluation with { Problems = ["The dimensions leave no material."] };
        }

        var mass = HasMass(type) ? section.Area * 0.000001 * Density(type, grade) : (double?)null;
        var properties = new List<NamedValue>
        {
            new("Description", description),
            new("Standard", evaluation.Standard),
            new("Grade", grade),
            new("Profile", type.Label),
            new("Size", size.Label),
        };
        for (var i = 0; i < keys.Count; i++)
        {
            if (keys[i] == "slope")
            {
                properties.Add(new("Dim_slope", Fmt(values[i]) + " %"));
            }
            else if (!(keys[i] == "ins" && values[i] == 0))
            {
                properties.Add(new("Dim_" + keys[i], $"{Fmt(values[i])} {type.Unit}"));
            }
        }

        AddSectionProperties(properties, type, section, bare, mass);

        return evaluation with
        {
            AreaMm2 = section.Area,
            MassPerMetreKg = mass,
            Properties = properties,
            Outline = outline,
            PreviewLoops = [.. outline.Loops.Select(l => new ProfilePreviewLoop(ProfileGeometry.Sample(l), l.Construction))],
            PiercePoints = PiercePoints(type.Shape, outline, section),
        };
    }

    /// <summary>A file or folder name with the characters Windows refuses replaced by "-".</summary>
    public static string SafeName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var chars = name.Trim().Select(c => c is '\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|' || char.IsControl(c) ? '-' : c);
        return new string([.. chars]);
    }

    /// <summary>Checks before modelling; the first problem, or null.</summary>
    private static string? Check(string shape, List<string> keys, double[] values, Func<string, double> v)
    {
        for (var i = 0; i < keys.Count; i++)
        {
            var label = ProfileShapes.KeyLabel(shape, keys[i]);
            if (!double.IsFinite(values[i]) || Math.Abs(values[i]) > 100_000)
            {
                return label + " isn't a usable number.";
            }

            if (keys[i] is "r" or "ro" or "ri" or "r1" or "r2" or "slope" or "ins")
            {
                if (values[i] < 0)
                {
                    return label + " can't be negative.";
                }
            }
            else if (values[i] <= 0)
            {
                return label + " must be more than 0.";
            }
        }

        double t = v("t"), ri = v("ri"), s = v("slope") / 100;
        var problem = shape switch
        {
            "CHS" or "DUCTC" when t >= v("OD") / 2 => "Wall is too thick for the diameter.",
            "RHS" when 2 * t >= v("B") || 2 * t >= v("H") => "Wall is too thick for the section.",
            "DUCTR" when 2 * t >= v("W") || 2 * t >= v("H") => "Wall is too thick for the duct.",
            "DUCTO" when v("W") < v("H") => "A flat oval duct's width must be at least its height.",
            "DUCTO" when 2 * t >= v("H") => "Wall is too thick for the duct.",
            "I" or "C" or "IT" when 2 * v("tf") >= v("d") => "Flanges are too thick for the depth.",
            "I" or "C" or "IT" when v("tw") >= v("bf") * (shape == "C" ? 0.9 : 1) => "Web is too thick for the flange width.",
            "I" or "C" or "IT" when s > 0 && v("tf") - (s * (shape == "C" ? v("bf") / 2 : (v("bf") - v("tw")) / 4)) <= 0.1 =>
                "Flange slope leaves no thickness at the toe.",
            "T" when v("tf") >= v("d") => "Flange is too thick for the depth.",
            "T" when v("tw") >= v("bf") => "Stem is too thick for the flange width.",
            "L" or "LCF" when t >= v("a") || t >= v("b") => "Thickness must be less than both legs.",
            "CCF" when 2 * t >= v("d") || t >= v("bf") => "Thickness is too big for the section.",
            "LC" or "LZ" when 2 * t >= v("D") => "Thickness is too big for the depth.",
            "LC" or "LZ" when 2 * v("L") >= v("D") => "Lips are too long for the depth.",
            "LC" or "LZ" when v("L") <= t => "Lips must be longer than the thickness.",
            "LZ" when 2 * t >= v("F") || v("F") > v("E") => "Flange F must be more than 2 x thickness and not more than flange E.",
            "STRUT" or "STRUT2" when (v("W") - v("slot")) / 2 <= (2 * t) + (2 * ri) => "Slot is too wide for the channel.",
            "STRUT" or "STRUT2" when v("lip") >= v("H") - t - ri => "Lips are too long for the depth.",
            "STRUT" or "STRUT2" when v("lip") <= t + ri => "Lips must be longer than thickness + inside radius.",
            "TSLOT" => CheckTSlot(v),
            _ => null,
        };
        return problem ?? ProfileShapes.Build(shape, v).Loops
            .Select(l => ProfileGeometry.TryCurves(l, out _))
            .FirstOrDefault(p => p is not null);
    }

    private static string? CheckTSlot(Func<string, double> v)
    {
        double module = v("mod"), uw = v("uw"), depth = v("sd");
        bool Whole(double length) => Math.Abs((length / module) - Math.Round(length / module)) <= 0.001 && length / module <= 50;
        return !Whole(v("W")) || !Whole(v("H")) ? "Width and height must be whole multiples of the module."
            : v("slot") >= uw ? "Slot opening must be narrower than the undercut."
            : v("lip") >= depth ? "Slot lip must be thinner than the slot depth."
            : (module / 2) - (uw / 2) <= depth ? "Undercut is too wide (slots on adjacent faces would meet)."
            : (2 * depth) + v("bore") >= module ? "Slots are too deep for the centre bore."
            : null;
    }

    /// <summary>Timber and T-slot framing get no mass (density varies / outline simplified).</summary>
    private static bool HasMass(ProfileType type) =>
        type.Shape is not ("TIMBER" or "TSLOT") && !type.Key.Contains("IJOIST", StringComparison.Ordinal);

    /// <summary>kg/m³: steel, or stainless / aluminium when the grade or region says so.</summary>
    private static double Density(ProfileType type, string grade)
    {
        if (grade.Contains("alumin", StringComparison.OrdinalIgnoreCase) || type.IsAluminium || AluminiumAlloy().IsMatch(grade))
        {
            return 2700;
        }

        return grade.Contains("stainless", StringComparison.OrdinalIgnoreCase) || grade.StartsWith("1.", StringComparison.Ordinal)
            ? 7950
            : SteelDensity;
    }

    /// <summary>Half width and height of the bounding box.</summary>
    private static (double X, double Y) HalfSize(ProfileOutline outline)
    {
        double hx = 0, hy = 0;
        foreach (var loop in outline.Loops)
        {
            var points = loop.Corners is { } corners
                ? corners.Select(c => (X: Math.Abs(c.X), Y: Math.Abs(c.Y)))
                : [(Math.Abs(loop.CentreX) + loop.Radius, Math.Abs(loop.CentreY) + loop.Radius)];
            foreach (var (x, y) in points)
            {
                hx = Math.Max(hx, x);
                hy = Math.Max(hy, y);
            }
        }

        return (hx, hy);
    }

    private static List<PlanePoint> PiercePoints(string shape, ProfileOutline outline, SectionProperties section)
    {
        var (hx, hy) = HalfSize(outline);
        var points = new List<PlanePoint>
        {
            new(-hx, -hy), new(0, -hy), new(hx, -hy), new(-hx, 0), new(hx, 0), new(-hx, hy), new(0, hy), new(hx, hy),
        };
        if (shape == "TSLOT")
        {
            return points;
        }

        double xc = section.CentroidX, yc = section.CentroidY;
        if (Math.Abs(xc) > 0.01 || Math.Abs(yc) > 0.01)
        {
            points.Add(new(xc, yc));
        }

        double sx = outline.ShearX, sy = outline.ShearY;
        if (outline.ShearKind == ShearCentreKind.Given && (Math.Abs(sx - xc) > 0.01 || Math.Abs(sy - yc) > 0.01) &&
            (Math.Abs(sx) > 0.01 || Math.Abs(sy) > 0.01))
        {
            points.Add(new(sx, sy));
        }

        return points;
    }

    /// <summary>Centroid and shear centre are measured from the bounding-box centre (the sketch origin).</summary>
    private static void AddSectionProperties(List<NamedValue> list, ProfileType type, SectionProperties s,
        ProfileOutline bare, double? mass)
    {
        var inch = type.Unit == "in";
        list.Add(new("Area", Shown(s.Area, 2, inch)));
        if (mass is { } m)
        {
            list.Add(new("MassPerMetre", Math.Round(m * 1000).ToString("0", CultureInfo.InvariantCulture) + " g/m"));
            if (inch)
            {
                list.Add(new("WeightPerFoot", Fmt(m * PoundsPerFootPerKilogramPerMetre) + " lb/ft"));
            }
        }

        if (type.Shape == "TSLOT")
        {
            list.Add(new("SectionNote", "Simplified outline - use the supplier's section properties"));
            return;
        }

        var (hx, hy) = HalfSize(bare);
        list.Add(new("Ix", Shown(s.Ix, 4, inch)));
        list.Add(new("Iy", Shown(s.Iy, 4, inch)));
        list.Add(new("Zx", Shown(s.Ix / (hy + Math.Abs(s.CentroidY)), 3, inch)));
        list.Add(new("Zy", Shown(s.Iy / (hx + Math.Abs(s.CentroidX)), 3, inch)));
        list.Add(new("rx", Shown(Math.Sqrt(s.Ix / s.Area), 1, inch)));
        list.Add(new("ry", Shown(Math.Sqrt(s.Iy / s.Area), 1, inch)));
        if (Math.Abs(s.Ixy) > 0.0001 * (s.Ix + s.Iy))
        {
            var rr = Math.Sqrt(Math.Pow((s.Ix - s.Iy) / 2, 2) + (s.Ixy * s.Ixy));
            double iu = ((s.Ix + s.Iy) / 2) + rr, iv = ((s.Ix + s.Iy) / 2) - rr;
            var angle = 0.5 * Math.Atan2(-2 * s.Ixy, s.Ix - s.Iy) * 180 / Math.PI;
            list.Add(new("Iu", Shown(iu, 4, inch)));
            list.Add(new("Iv", Shown(iv, 4, inch)));
            list.Add(new("rv", Shown(Math.Sqrt(iv / s.Area), 1, inch)));
            list.Add(new("PrincipalAngle", Fmt(angle) + " deg"));
        }

        const string FromCentre = " from the bounding-box centre";
        list.Add(new("Centroid", $"{Shown(s.CentroidX, 1, inch)}, {Shown(s.CentroidY, 1, inch)}{FromCentre}"));
        if (bare.ShearKind == ShearCentreKind.Given)
        {
            list.Add(new("ShearCentre", $"{Shown(bare.ShearX, 1, inch)}, {Shown(bare.ShearY, 1, inch)}{FromCentre}"));
        }
        else if (bare.ShearKind == ShearCentreKind.AtCentroid)
        {
            list.Add(new("ShearCentre", "at the centroid"));
        }
    }

    /// <summary>A value in mm^power shown in the type's units: mm (I in 10^6 mm4, Z in 10^3 mm3) or inches.</summary>
    private static string Shown(double x, int power, bool inch)
    {
        // Rounding noise on a symmetric section is zero
        if (Math.Abs(x) < 1e-6)
        {
            x = 0;
        }

        var unitPower = power > 1 ? power.ToString(CultureInfo.InvariantCulture) : "";
        if (inch)
        {
            return $"{Significant(x / Math.Pow(ProfileType.MillimetresPerInch, power))} in{unitPower}";
        }

        return power switch
        {
            4 => Significant(x / 1_000_000) + " x10^6 mm4",
            3 => Significant(x / 1000) + " x10^3 mm3",
            _ => $"{Significant(x)} mm{unitPower}",
        };
    }

    /// <summary>Four significant figures, trailing zeros trimmed.</summary>
    public static string Significant(double x)
    {
        if (x == 0)
        {
            return "0";
        }

        var magnitude = (int)Math.Floor(Math.Log10(Math.Abs(x)));
        if (magnitude >= 3)
        {
            return Math.Round(x).ToString("0", CultureInfo.InvariantCulture);
        }

        var text = x.ToString("F" + (3 - magnitude).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        return text.Contains('.', StringComparison.Ordinal) ? text.TrimEnd('0').TrimEnd('.') : text;
    }

    private static string Fmt(double v) => v.ToString("0.0##", CultureInfo.InvariantCulture);
}
