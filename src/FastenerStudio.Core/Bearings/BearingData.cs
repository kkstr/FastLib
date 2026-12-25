using System.Globalization;

namespace FastenerStudio.Core.Bearings;

public enum BearingKind
{
    DeepGroove,
    AngularContact,
    CylindricalRoller,
    Thrust,
}

/// <summary>Boundary dimensions of one size, mm. <paramref name="Width"/> is the height of a thrust bearing.</summary>
public sealed record BearingSize(int BoreCode, double Bore, double Outside, double Width, double CornerRadius);

/// <param name="Key">The designation digits before the bore code, e.g. "62", "72", "511"; for NU bearings "2" or "3".</param>
public sealed record BearingSeries(string Key, string Label, IReadOnlyList<BearingSize> Sizes)
{
    public BearingSize? Find(int boreCode) => Sizes.FirstOrDefault(s => s.BoreCode == boreCode);
}

public sealed record BearingType(string Id, BearingKind Kind, string Label, string DescriptionName, string Standard,
    string Tolerance, IReadOnlyList<BearingSeries> Series)
{
    /// <summary>For the ribbon button.</summary>
    public string ShortName => Kind switch
    {
        BearingKind.DeepGroove => "Deep Groove",
        BearingKind.AngularContact => "Angular Contact",
        BearingKind.CylindricalRoller => "Cylindrical Roller",
        _ => "Thrust Ball",
    };

    public BearingSeries? FindSeries(string? key) => Series.FirstOrDefault(s => s.Key == key);
}

/// <summary>
/// ISO 15 / ISO 104 boundary dimensions, the same for every supplier. Copied string for string from
/// BearingGenerator.bas (a test keeps them identical): bore codes 00 to 20, "-" = no such size.
/// </summary>
public static class BearingData
{
    private const string S60D = "26 28 32 35 42 47 55 62 68 75 80 90 95 100 110 115 125 130 140 145 150";
    private const string S60B = "8 8 9 10 12 12 13 14 15 16 16 18 18 18 20 20 22 22 24 24 24";
    private const string S60R = "0.3 0.3 0.3 0.3 0.6 0.6 1 1 1 1 1 1.1 1.1 1.1 1.1 1.1 1.1 1.1 1.5 1.5 1.5";
    private const string S62D = "30 32 35 40 47 52 62 72 80 85 90 100 110 120 125 130 140 150 160 170 180";
    private const string S62B = "9 10 11 12 14 15 16 17 18 19 20 21 22 23 24 25 26 28 30 32 34";
    private const string S62R = "0.6 0.6 0.6 0.6 1 1 1 1.1 1.1 1.1 1.1 1.5 1.5 1.5 1.5 1.5 2 2 2 2.1 2.1";
    private const string S63D = "35 37 42 47 52 62 72 80 90 100 110 120 130 140 150 160 170 180 190 200 215";
    private const string S63B = "11 12 13 14 15 17 19 21 23 25 27 29 31 33 35 37 39 41 43 45 47";
    private const string S63R = "0.6 1 1 1 1.1 1.1 1.1 1.5 1.5 1.5 2 2 2.1 2.1 2.1 2.1 2.1 3 3 3 3";
    private const string S511D = "24 26 28 30 35 42 47 52 60 65 70 78 85 90 95 100 105 110 120 - 135";
    private const string S511T = "9 9 9 9 10 11 11 12 13 14 14 16 17 18 18 19 19 19 22 - 25";
    // 51104 and 51111 as in NSK's online catalogue (read 2026-12-25), which SKF's agrees with. The macro had 0.6 and 1 (corrected 2026-12-25).
    private const string S511R = "0.3 0.3 0.3 0.3 0.3 0.6 0.6 0.6 0.6 0.6 0.6 0.6 1 1 1 1 1 1 1 - 1";
    private const string S512D = "26 28 32 35 40 47 52 62 68 73 78 90 95 100 105 110 115 125 135 - 150";
    private const string S512T = "11 11 12 12 14 15 16 18 19 20 22 25 26 27 27 27 28 31 35 - 38";
    private const string S512R = "0.6 0.6 0.6 0.6 0.6 0.6 0.6 1 1 1 1 1 1 1 1 1 1 1 1.1 - 1.1";

    public static IReadOnlyList<BearingType> Types { get; } =
    [
        new("deep-groove", BearingKind.DeepGroove, "Deep groove ball bearing", "DEEP GROOVE BALL BEARING",
            "ISO 15", "Normal (ISO 492)",
            [
                Series("60", "60xx (dimension series 10)", S60D, S60B, S60R),
                Series("62", "62xx (dimension series 02)", S62D, S62B, S62R),
                Series("63", "63xx (dimension series 03)", S63D, S63B, S63R),
            ]),
        new("angular-contact", BearingKind.AngularContact, "Angular contact ball bearing, 40°", "ANGULAR CONTACT BALL BEARING",
            "ISO 15", "Normal (ISO 492)",
            [
                Series("72", "72xx B (dimension series 02)", S62D, S62B, S62R),
                Series("73", "73xx B (dimension series 03)", S63D, S63B, S63R),
            ]),
        new("cylindrical-nu", BearingKind.CylindricalRoller, "Cylindrical roller bearing, NU", "CYLINDRICAL ROLLER BEARING",
            "ISO 15", "Normal (ISO 492)",
            [
                Series("2", "NU 2xx (dimension series 02)", S62D, S62B, S62R, firstCode: 2),
                Series("3", "NU 3xx (dimension series 03)", S63D, S63B, S63R, firstCode: 3),
            ]),
        new("thrust", BearingKind.Thrust, "Thrust ball bearing, single direction", "THRUST BALL BEARING",
            "ISO 104", "Normal (ISO 199)",
            [
                Series("511", "511xx (dimension series 11)", S511D, S511T, S511R),
                Series("512", "512xx (dimension series 12)", S512D, S512T, S512R),
            ]),
    ];

    public static BearingType? Find(string? id) => Types.FirstOrDefault(t => t.Id == id);

    /// <summary>Bore codes 00 to 03 are special; from 04 the bore is five times the code.</summary>
    public static double BoreFor(int code) => code switch
    {
        0 => 10,
        1 => 12,
        2 => 15,
        3 => 17,
        _ => 5 * code,
    };

    private static BearingSeries Series(string key, string label, string outside, string width, string radius, int firstCode = 0)
    {
        var d = outside.Split(' ');
        var b = width.Split(' ');
        var r = radius.Split(' ');
        var sizes = Enumerable.Range(firstCode, d.Length - firstCode)
            .Where(code => d[code] != "-")
            .Select(code => new BearingSize(code, BoreFor(code), Number(d[code]), Number(b[code]), Number(r[code])))
            .ToList();
        return new BearingSeries(key, label, sizes);
    }

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
}
