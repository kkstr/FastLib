using System.Globalization;

namespace FastenerStudio.Core.Profiles;

/// <summary>One catalogue size; values are in the type's own unit, in the order of its shape's keys.</summary>
public sealed record ProfileSize(string Label, string FileName, IReadOnlyList<double> Values);

/// <summary>A profile type: one folder of sizes, e.g. Australian universal beams.</summary>
/// <param name="Unit">"mm" or "in".</param>
/// <param name="Prefix">Goes before the size in the Description ("SHS"); often empty.</param>
public sealed record ProfileType(string Key, string Region, string Label, string Folder, string Standard, string Grade,
    string Shape, string Unit, string Prefix, IReadOnlyList<ProfileSize> Sizes)
{
    public const double MillimetresPerInch = 25.4;

    public double UnitFactor => Unit == "in" ? MillimetresPerInch : 1;

    /// <summary>The standard's folder in the weldment profiles tree.</summary>
    public string RegionFolder => Region switch
    {
        "Australia (AS/NZS)" => "AS-NZS",
        "Europe (EN)" => "EN",
        "USA (AISC / ASME)" => "US",
        _ => Region.StartsWith("Aluminium", StringComparison.Ordinal) ? "Aluminium" : ProfileEvaluator.SafeName(Region),
    };

    public bool IsAluminium => Region.StartsWith("Aluminium", StringComparison.Ordinal);
}

/// <summary>
/// The built-in catalogue (port of the macro's Cat0..Cat87 and GradeList). A header line
/// "#key|region|label|folder|standard|grade|shape|unit|prefix" is followed by its sizes,
/// "label~file name~values".
/// </summary>
public static class ProfileCatalogue
{
    private static readonly Lazy<IReadOnlyList<ProfileType>> Loaded = new(() =>
    {
        using var stream = typeof(ProfileCatalogue).Assembly.GetManifestResourceStream("profiles.txt")
            ?? throw new InvalidOperationException("The profile catalogue is missing from the program.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    });

    private static volatile IReadOnlyList<ProfileType>? _withExtra;

    /// <summary>The built-in catalogue with the owner's own sizes, if any, put in.</summary>
    public static IReadOnlyList<ProfileType> Types => _withExtra ?? Loaded.Value;

    /// <summary>The catalogue the program shipped with.</summary>
    public static IReadOnlyList<ProfileType> BuiltIn => Loaded.Value;

    /// <summary>Puts the owner's CSV (see <see cref="ProfileCsv"/>) over the built-in catalogue; null or empty takes it away.</summary>
    public static ProfileCsvReport UseExtra(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv))
        {
            _withExtra = null;
            return ProfileCsvReport.None;
        }

        var (types, report) = ProfileCsv.Apply(csv, Loaded.Value);
        _withExtra = types;
        return report;
    }

    public static ProfileType? Find(string? key) =>
        Types.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<ProfileType> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var types = new List<ProfileType>();
        var sizes = new List<ProfileSize>();
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (line[0] == '#')
            {
                var h = line[1..].Split('|');
                sizes = [];
                types.Add(new ProfileType(h[0], h[1], h[2], h[3], h[4], h[5], h[6], h[7], h[8], sizes));
            }
            else
            {
                var p = line.Split('~');
                sizes.Add(new ProfileSize(p[0], p[1], [.. p[2].Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture))]));
            }
        }

        return types;
    }

    /// <summary>The grades offered for a type; its usual grade is always one of them.</summary>
    public static IReadOnlyList<string> Grades(ProfileType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var list = type.Key switch
        {
            "AU_CHS" or "AU_SHS" or "AU_RHS" => "C250L0|C350L0|C450L0",
            "AU_PIPEM" or "AU_PIPEH" => "AS 1074|C250L0|C350L0",
            "AU_UB" or "AU_UC" or "AU_PFC" or "AU_EA" or "AU_UA" or "AU_FLAT" => "300|300PLUS|350|300L0|350L0",
            "AU_RBAR" or "AU_SBAR" => "300|350|1020|1045|4140|304 stainless|316 stainless",
            "AU_MGP" => "MGP10|MGP12|MGP15",
            "AU_F17" => "F14|F17|F27",
            "EU_CHS" or "EU_SHS" or "EU_RHS" => "S235JRH|S275J0H|S275J2H|S355J0H|S355J2H|S420MH|S460MH",
            "EU_PIPEM" or "EU_PIPEH" => "S195T",
            "EU_RBAR" or "EU_SBAR" => "S235JR|S275JR|S355J2|C45|42CrMo4|1.4301 stainless|1.4404 stainless",
            "EU_C24" or "EU_CLS" => "C16|C24|C30|GL24h|GL28h",
            "US_HSSSQ" or "US_HSSRECT" or "US_HSSRND" => "A500 Gr B|A500 Gr C|A1085",
            "US_PIPE40" or "US_PIPE80" => "A53 Gr B|A106 Gr B|304 stainless|316 stainless",
            "US_W" or "US_WT" => "A992|A572 Gr 50|A36",
            "US_RBAR" or "US_SBAR" => "A36|1018|1045|4140|304 stainless|316 stainless",
            "US_LUMBER" => "SPF No.2|DF-L No.2|SYP No.2|Select Structural",
            "AU_TFB" or "AU_BT" or "AU_CT" => "300|300PLUS|350",
            "AU_CEE" or "AU_ZED" => "G450 Z350|G450 Z450|G500 Z350",
            "AU_CFA" or "AU_CFC" => "C450L0|C350L0",
            "EU_CFA" or "EU_CFC" => "S235JR|S355MC|S420MC",
            "AU_STRUT" or "AU_STRUT2" or "EU_STRUT" or "EU_STRUT2" => "Pre-galvanised|Hot-dip galvanised|304 stainless|316 stainless",
            "US_STRUT" or "US_STRUT2" => "Pre-galvanized|Hot-dip galvanized|304 stainless|316 stainless",
            "AU_LVL" => "LVL11|LVL13|LVL14|LVL15",
            "AU_GLULAM" => "GL8|GL10|GL13|GL17|GL18",
            "EU_GLULAM" => "GL24h|GL28h|GL30c|GL32h",
            "EU_LVL" => "LVL 48 P|LVL 50 P",
            "US_LVL" => "1.9E|2.0E|2.2E",
            "US_GLULAM" => "24F-V4|24F-V8|20F-V7",
            "AU_IJOIST" or "EU_IJOIST" or "US_IJOIST" => "Typical",
            "AL_TSLOT" => "6063-T5|6063-T6",
            _ when type.Key.StartsWith("AL_", StringComparison.Ordinal) || type.IsAluminium => "6060-T5|6061-T6|6063-T5|6063-T6|6005A-T6",
            _ when type.Key.Contains("DUCT", StringComparison.Ordinal) => "Galvanised steel|Stainless 304|Aluminium",
            _ when type.Key.StartsWith("EU_", StringComparison.Ordinal) => "S235JR|S275JR|S355J0|S355J2", // EN sections, angles, flats
            _ => "A36|A572 Gr 50", // US channels, angles, flats
        };
        var grades = list.Split('|').ToList();
        if (!grades.Contains(type.Grade))
        {
            grades.Insert(0, type.Grade);
        }

        return grades;
    }
}
