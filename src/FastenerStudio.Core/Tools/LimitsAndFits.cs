using System.Globalization;

namespace FastenerStudio.Core.Tools;

/// <summary>One limit of size's tolerance zone, in micrometres from the basic size.</summary>
public sealed record ToleranceZone(string Designation, double Upper, double Lower, double It);

/// <summary>The answer for one hole and shaft pair.</summary>
public sealed record FitResult(
    bool IsValid,
    IReadOnlyList<string> Problems,
    double Size,
    ToleranceZone? Hole,
    ToleranceZone? Shaft,
    double HoleMin,
    double HoleMax,
    double ShaftMin,
    double ShaftMax,
    /// <summary>Smallest clearance in micrometres; negative = interference.</summary>
    double MinClearance,
    /// <summary>Largest clearance in micrometres; negative = interference.</summary>
    double MaxClearance,
    string Kind,
    IReadOnlyList<string> Notes);

/// <summary>
/// ISO 286-1:1988 limits and fits (basic sizes up to 500 mm): standard tolerance grades and the fundamental
/// deviations of the letters in common use. Values are transcribed from tables 1, 2 and 3 of the standard
/// (read from IS 919 Part 1:1993, its identical Indian publication); holes follow ISO 286-1's general rule
/// from the shaft values. Letters a, b, j, t, v, x, y, z... are not offered. Check against your own copy.
/// </summary>
public static class LimitsAndFits
{
    public const double MaxSize = 500;
    public const int FirstGrade = 1;
    public const int LastGrade = 18;

    /// <summary>The steps of table 1, as their upper bounds (the first covers up to and including 3 mm).</summary>
    private static readonly double[] ItBounds = [3, 6, 10, 18, 30, 50, 80, 120, 180, 250, 315, 400, 500];

    /// <summary>The finer steps of tables 2 and 3.</summary>
    private static readonly double[] DeviationBounds =
        [3, 6, 10, 14, 18, 24, 30, 40, 50, 65, 80, 100, 120, 140, 160, 180, 200, 225, 250, 280, 315, 355, 400, 450, 500];

    // IT1 to IT18 in micrometres, one row per step of ItBounds (table 1; the IT12 and later are millimetres x 1000)
    private static readonly double[][] It =
    [
        [0.8, 1.2, 2, 3, 4, 6, 10, 14, 25, 40, 60, 100, 140, 250, 400, 600, 1000, 1400],
        [1, 1.5, 2.5, 4, 5, 8, 12, 18, 30, 48, 75, 120, 180, 300, 480, 750, 1200, 1800],
        [1, 1.5, 2.5, 4, 6, 9, 15, 22, 36, 58, 90, 150, 220, 360, 580, 900, 1500, 2200],
        [1.2, 2, 3, 5, 8, 11, 18, 27, 43, 70, 110, 180, 270, 430, 700, 1100, 1800, 2700],
        [1.5, 2.5, 4, 6, 9, 13, 21, 33, 52, 84, 130, 210, 330, 520, 840, 1300, 2100, 3300],
        [1.5, 2.5, 4, 7, 11, 16, 25, 39, 62, 100, 160, 250, 390, 620, 1000, 1600, 2500, 3900],
        [2, 3, 5, 8, 13, 19, 30, 46, 74, 120, 190, 300, 460, 740, 1200, 1900, 3000, 4600],
        [2.5, 4, 6, 10, 15, 22, 35, 54, 87, 140, 220, 350, 540, 870, 1400, 2200, 3500, 5400],
        [3.5, 5, 8, 12, 18, 25, 40, 63, 100, 160, 250, 400, 630, 1000, 1600, 2500, 4000, 6300],
        [4.5, 7, 10, 14, 20, 29, 46, 72, 115, 185, 290, 460, 720, 1150, 1850, 2900, 4600, 7200],
        [6, 8, 12, 16, 23, 32, 52, 81, 130, 210, 320, 520, 810, 1300, 2100, 3200, 5200, 8100],
        [7, 9, 13, 18, 25, 36, 57, 89, 140, 230, 360, 570, 890, 1400, 2300, 3600, 5700, 8900],
        [8, 10, 15, 20, 27, 40, 63, 97, 155, 250, 400, 630, 970, 1550, 2500, 4000, 6300, 9700],
    ];

    // Fundamental deviations of shafts in micrometres, as magnitudes: for c to g the upper deviation es is minus
    // this; for k to u it is the lower deviation ei. Letters d to g, k, m, n and p change at the steps of table 1;
    // c, r, s and u at the finer steps of DeviationBounds.
    private static readonly double[] C = [60, 70, 80, 95, 95, 110, 110, 120, 130, 140, 150, 170, 180, 200, 210, 230, 240, 260, 280, 300, 330, 360, 400, 440, 480];
    private static readonly double[] D = [20, 30, 40, 50, 65, 80, 100, 120, 145, 170, 190, 210, 230];
    private static readonly double[] E = [14, 20, 25, 32, 40, 50, 60, 72, 85, 100, 110, 125, 135];
    private static readonly double[] F = [6, 10, 13, 16, 20, 25, 30, 36, 43, 50, 56, 62, 68];
    private static readonly double[] G = [2, 4, 5, 6, 7, 9, 10, 12, 14, 15, 17, 18, 20];
    private static readonly double[] K = [0, 1, 1, 1, 2, 2, 2, 3, 3, 4, 4, 4, 5];
    private static readonly double[] M = [2, 4, 6, 7, 8, 9, 11, 13, 15, 17, 20, 21, 23];
    private static readonly double[] N = [4, 8, 10, 12, 15, 17, 20, 23, 27, 31, 34, 37, 40];
    private static readonly double[] P = [6, 12, 15, 18, 22, 26, 32, 37, 43, 50, 56, 62, 68];
    private static readonly double[] R = [10, 15, 19, 23, 23, 28, 28, 34, 34, 41, 43, 51, 54, 63, 65, 68, 77, 80, 84, 94, 98, 108, 114, 126, 132];
    private static readonly double[] S = [14, 19, 23, 28, 28, 35, 35, 43, 43, 53, 59, 71, 79, 92, 100, 108, 122, 130, 140, 158, 170, 190, 208, 232, 252];
    private static readonly double[] U = [18, 23, 28, 33, 33, 41, 48, 60, 70, 87, 102, 124, 144, 170, 190, 210, 236, 258, 284, 315, 350, 390, 435, 490, 540];

    /// <summary>For each letter: the magnitudes and whether they are by fine step.</summary>
    private static readonly Dictionary<string, (double[] Values, bool Fine)> Letters = new(StringComparer.Ordinal)
    {
        ["c"] = (C, true), ["d"] = (D, false), ["e"] = (E, false), ["f"] = (F, false), ["g"] = (G, false),
        ["k"] = (K, false), ["m"] = (M, false), ["n"] = (N, false), ["p"] = (P, false),
        ["r"] = (R, true), ["s"] = (S, true), ["u"] = (U, true),
    };

    /// <summary>Letters offered for shafts, in the order of the standard.</summary>
    public static IReadOnlyList<string> ShaftLetters { get; } = ["c", "d", "e", "f", "g", "h", "js", "k", "m", "n", "p", "r", "s", "u"];

    /// <summary>Letters offered for holes: the shaft letters in capitals.</summary>
    public static IReadOnlyList<string> HoleLetters { get; } = [.. ShaftLetters.Select(l => l.ToUpperInvariant())];

    /// <summary>Pairs in common use: the hole basis ones first, then shaft basis. Offered as shortcuts only.</summary>
    public static IReadOnlyList<(string Hole, string Shaft)> CommonFits { get; } =
    [
        ("H11", "c11"), ("H9", "d9"), ("H8", "f7"), ("H7", "g6"), ("H7", "h6"), ("H7", "k6"), ("H7", "n6"), ("H7", "p6"), ("H7", "s6"), ("H7", "u6"),
        ("C11", "h11"), ("D9", "h9"), ("F8", "h7"), ("G7", "h6"), ("K7", "h6"), ("N7", "h6"), ("P7", "h6"), ("S7", "h6"), ("U7", "h6"),
    ];

    private static int ItStep(double size) => Array.FindIndex(ItBounds, b => size <= b);

    private static int DeviationStep(double size) => Array.FindIndex(DeviationBounds, b => size <= b);

    /// <summary>The standard tolerance IT of a grade, micrometres.</summary>
    public static double Tolerance(double size, int grade) => It[ItStep(size)][grade - 1];

    /// <summary>Δ of the standard: the difference of two neighbouring grades, added for K, M, N and P to U (the table gives
    /// 0 for sizes up to 3 mm, whose deviations are listed outright).</summary>
    private static double Delta(double size, int grade) => size <= 3 ? 0 : Tolerance(size, grade) - Tolerance(size, grade - 1);

    private static double Magnitude(string letter, double size)
    {
        var (values, fine) = Letters[letter];
        return values[fine ? DeviationStep(size) : ItStep(size)];
    }

    /// <summary>Parses "H7", "g6", "JS9" or "p6": the letters, then the grade.</summary>
    public static bool TryParse(string text, out string letter, out int grade)
    {
        letter = "";
        grade = 0;
        var digits = text.Trim().TakeWhile(c => !char.IsDigit(c)).Count();
        var trimmed = text.Trim();
        return digits > 0 && int.TryParse(trimmed[digits..], NumberStyles.None, CultureInfo.InvariantCulture, out grade)
            && (letter = trimmed[..digits]) is { Length: > 0 };
    }

    private static string? Problem(double size, string letter, int grade, bool hole)
    {
        var name = hole ? "hole" : "shaft";
        if (!(size > 0 && size <= MaxSize))
        {
            return $"The size has to be over 0 and up to {MaxSize.ToString("0", CultureInfo.InvariantCulture)} mm.";
        }

        if (grade is < FirstGrade or > LastGrade)
        {
            return $"The {name}'s grade has to be IT{FirstGrade} to IT{LastGrade}.";
        }

        var offered = hole ? HoleLetters : ShaftLetters;
        if (!offered.Contains(letter, StringComparer.Ordinal))
        {
            return $"“{letter}” isn’t one of the {name} letters offered: {string.Join(", ", offered)}.";
        }

        if (letter.ToUpperInvariant() is "K" or "M" or "N" or "P" or "R" or "S" or "U" && hole && grade < 3)
        {
            return $"{letter}{grade.ToString(CultureInfo.InvariantCulture)} isn’t defined: the Δ of the standard starts at IT3.";
        }

        return null;
    }

    /// <summary>The tolerance zone of a shaft, or null with the reason.</summary>
    public static ToleranceZone? Shaft(double size, string letter, int grade, out string? problem)
    {
        problem = Problem(size, letter, grade, hole: false);
        if (problem is not null)
        {
            return null;
        }

        var it = Tolerance(size, grade);
        double upper;
        switch (letter)
        {
            case "h":
                upper = 0;
                break;
            case "js":
                upper = it / 2;
                return new ToleranceZone($"{letter}{grade}", upper, -upper, it);
            case "c" or "d" or "e" or "f" or "g":
                upper = -Magnitude(letter, size);
                break;
            case "k":
                upper = (grade is >= 4 and <= 7 ? Magnitude(letter, size) : 0) + it;
                break;
            default: // m, n, p, r, s, u
                upper = Magnitude(letter, size) + it;
                break;
        }

        return new ToleranceZone($"{letter}{grade}", upper, upper - it, it);
    }

    /// <summary>The tolerance zone of a hole, or null with the reason.</summary>
    public static ToleranceZone? Hole(double size, string letter, int grade, out string? problem)
    {
        problem = Problem(size, letter, grade, hole: true);
        if (problem is not null)
        {
            return null;
        }

        var it = Tolerance(size, grade);
        var shaft = letter.ToLowerInvariant();
        double lower;
        double upper;
        switch (letter)
        {
            case "H":
                return new ToleranceZone($"{letter}{grade}", it, 0, it);
            case "JS":
                return new ToleranceZone($"{letter}{grade}", it / 2, -it / 2, it);
            case "C" or "D" or "E" or "F" or "G":
                lower = Magnitude(shaft, size);
                return new ToleranceZone($"{letter}{grade}", lower + it, lower, it);
            case "K":
                upper = grade <= 8 ? -Magnitude(shaft, size) + Delta(size, grade) : 0;
                break;
            case "M":
                upper = -Magnitude(shaft, size) + (grade <= 8 ? Delta(size, grade) : 0);
                // The standard's special case
                if (grade == 6 && size > 250 && size <= 315)
                {
                    upper = -9;
                }

                break;
            case "N":
                upper = grade <= 8 ? -Magnitude(shaft, size) + Delta(size, grade) : size <= 3 ? -4 : 0;
                break;
            default: // P, R, S, U
                upper = -Magnitude(shaft, size) + (grade <= 7 ? Delta(size, grade) : 0);
                break;
        }

        return new ToleranceZone($"{letter}{grade}", upper, upper - it, it);
    }

    /// <summary>Works out a hole and shaft of one basic size.</summary>
    public static FitResult Evaluate(double size, string holeCode, string shaftCode)
    {
        var problems = new List<string>();
        ToleranceZone? hole = null;
        ToleranceZone? shaft = null;
        if (!TryParse(holeCode, out var hl, out var hg))
        {
            problems.Add($"“{holeCode}” isn’t a hole tolerance: write a capital letter and a grade, such as H7.");
        }
        else
        {
            hole = Hole(size, hl, hg, out var p);
            if (p is not null)
            {
                problems.Add(p);
            }
        }

        if (!TryParse(shaftCode, out var sl, out var sg))
        {
            problems.Add($"“{shaftCode}” isn’t a shaft tolerance: write a small letter and a grade, such as g6.");
        }
        else
        {
            shaft = Shaft(size, sl, sg, out var p);
            if (p is not null && !problems.Contains(p))
            {
                problems.Add(p);
            }
        }

        if (hole is null || shaft is null || problems.Count > 0)
        {
            return new FitResult(false, problems, size, null, null, 0, 0, 0, 0, 0, 0, "", []);
        }

        var min = hole.Lower - shaft.Upper;
        var max = hole.Upper - shaft.Lower;
        var kind = min >= 0 ? "Clearance fit" : max <= 0 ? "Interference fit" : "Transition fit";
        var notes = new List<string>();
        if (hl != "H" && sl != "h")
        {
            notes.Add("Neither part is on the hole or shaft basis (H or h): the standard prefers one of them.");
        }

        if (sl == "k" && sg is < 4 or > 7)
        {
            notes.Add($"k{sg.ToString(CultureInfo.InvariantCulture)}: the standard gives k a deviation only for IT4 to IT7; outside that it sits on the zero line.");
        }

        var shaftMin = size + (shaft.Lower / 1000);
        var shaftMax = size + (shaft.Upper / 1000);
        return new FitResult(true, problems, size, hole, shaft, size + (hole.Lower / 1000), size + (hole.Upper / 1000), shaftMin, shaftMax, min, max, kind, notes);
    }
}
