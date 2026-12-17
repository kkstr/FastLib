using System.Globalization;
using System.Text.RegularExpressions;

namespace FastenerStudio.Core.Bearings.Catalogue;

/// <summary>A run of text on a page, a table cell as a rule: its ends across the page and its height on it.</summary>
public sealed record TextCell(string Text, double Left, double Right, double Y);

/// <summary>What a page gave, or why a table page gave nothing.</summary>
public sealed record NskPage(IReadOnlyList<CatalogueTable> Tables, string? Problem);

/// <summary>
/// Turns the pages of NSK's rolling bearings catalogue into the same tables as SKF's. A page is a whole spread,
/// so a printed line holds everything about a size, and every column has a value or a dash on it. Each kind of
/// bearing is told which columns it has, in order; a page whose columns don't come to that number is reported
/// and left out, never guessed at. Columns are named with SKF's symbols where they mean the same, so the list,
/// drawings and models read both.
/// </summary>
public static partial class NskReader
{
    /// <summary>A column: "-" is read past, "name" is a designation, others are a figure. A closed column is
    /// the figure a shielded or sealed bearing has in place of the open one of the same symbol.</summary>
    private sealed record Column(string Kind, string Symbol = "", string Unit = "", string Title = "", bool Closed = false);

    /// <summary>The columns of a kind of page. With <see cref="Closed"/>, a line is two rows: the open bearing
    /// and the shielded or sealed ones, whose sizes differ.</summary>
    private sealed record Layout(string Section, string Title, Column[] Columns, Func<Line, IEnumerable<(string, int)>> Names,
        Func<Line, IEnumerable<(string, int)>>? Closed = null);

    private sealed record Line(string[] Cells, Column[] Columns)
    {
        public string Of(string kind) => Cells[Array.FindIndex(Columns, c => c.Kind == kind)];
    }

    private static Column Mm(string symbol, string title = "") => new("figure", symbol, "mm", title.Length > 0 ? title : symbol);

    private static Column Load(string symbol, string title) => new("load", symbol, "kN", title);

    private static Column Speed(string title) => new("figure", "n", "r/min", title);

    private static Column Factor(string symbol) => new("figure", symbol, "–", symbol);

    private static readonly Column Mass = new("figure", "m", "kg", "Mass");
    private static readonly Column Skip = new("-");

    private static Column Name(string kind = "name") => new(kind, "Designation", "", "Designation");

    private static readonly Column[] Sizes = [Mm("d"), Mm("D"), Mm("B"), Mm("r1,2 min")];
    private static readonly Column[] Radial = [Load("C", "Dynamic load rating"), Load("C0", "Static load rating")];
    private static readonly Column[] Thrust = [Load("C", "Dynamic load rating"), Load("C0", "Static load rating")];
    private static readonly Column[] TwoSpeeds = [Speed("Limiting speed, grease"), Speed("Limiting speed, oil")];

    // ---- Deep groove: the open, shielded and sealed bearing and the snap ring kinds share a line

    private static readonly Column[] DeepGrooveStart =
    [
        .. Sizes, .. Radial, Factor("f0"),
        Speed("Limiting speed, grease"), Speed("Limiting speed, DU and DDU seals"), Speed("Limiting speed, oil"),
        Name(), Name("zz"), Name("vv"), Name("dd"),
    ];

    private static readonly Layout[] DeepGroove =
    [
        new("1.1", "Single row deep groove ball bearings",
        [
            .. DeepGrooveStart, Name("n"), Name("nr"),
            Mm("C", "Face to snap ring groove"), Mm("b"), Mm("D3"), Mm("r0 max"), Skip, Mm("D4"), Mm("f"),
            Mm("da min"), Mm("da max"), Mm("Da max"), Mm("ra max"), Mm("Dx"), Mm("CY"), Mass,
        ], DeepGrooveNames),
        // The largest sizes have no snap ring kinds
        new("1.1", "Single row deep groove ball bearings",
            [.. DeepGrooveStart, Mm("da min"), Mm("da max"), Mm("Da max"), Mm("ra max"), Mass], DeepGrooveNames),
        // Bores over 240 mm are made open only
        new("1.1", "Single row deep groove ball bearings",
        [
            .. Sizes, .. Radial, Factor("f0"), .. TwoSpeeds, Name(),
            Mm("da min"), Mm("Da max"), Mm("ra max"), Mass,
        ], OneName),
    ];

    // ---- Extra small and miniature: the open bearing and the closed ones share a line but not their widths

    private static readonly Column Grams = new("grams", "m", "kg", "Mass");
    private static readonly Column ClosedGrams = Grams with { Closed = true };

    private static Column Closed(string symbol, string title = "") => Mm(symbol, title) with { Closed = true };

    private static readonly Column FlangeOutside = Mm("Df", "Flange outside diameter");
    private static readonly Column FlangeWidth = Mm("Cf", "Flange width");

    private static readonly Column[] MiniatureLoadsAndSpeeds = [.. Radial, Speed("Limiting speed, grease"), Speed("Limiting speed, oil")];

    private static readonly Column[] MiniatureSealedSpeeds =
        [.. Radial, Speed("Limiting speed, grease"), Speed("Limiting speed, DU and DDU seals"), Speed("Limiting speed, oil")];

    private static Layout Metric(Column[] loadsAndSpeeds) => new("1.7", "Extra small and miniature ball bearings",
        [
            Mm("d"), Mm("D"), Mm("B"), Closed("B"), Mm("r1,2 min"), Closed("r1,2 min"), .. loadsAndSpeeds,
            Name(), Name("shielded"), Name("suffix"), Name("vv"), Name("dd"),
            Mm("da min"), Mm("db max"), Mm("Da max"), Mm("Db min"), Mm("ra max"), Mm("rb max"), Grams, ClosedGrams,
        ], OpenName, ClosedNames);

    private static readonly Layout[] ExtraSmall =
    [
        Metric(MiniatureLoadsAndSpeeds),
        Metric(MiniatureSealedSpeeds),
        // Inch series: one corner radius and no sealed kinds
        new("1.7", "Extra small and miniature ball bearings",
        [
            Mm("d"), Mm("D"), Mm("B"), Closed("B"), Mm("r1,2 min"), .. MiniatureLoadsAndSpeeds, Name(), Name("shielded"),
            Mm("da min"), Mm("db max"), Mm("Da max"), Mm("Db min"), Mm("ra max"), Grams, ClosedGrams,
        ], OpenName, ClosedNames),
    ];

    private static Layout Flanged(Column[] loadsAndSpeeds) => new("1.8", "Extra small and miniature ball bearings with flange",
        [
            Mm("d"), Mm("D"), FlangeOutside, Closed("Df", "Flange outside diameter"), Mm("B"), Closed("B"),
            FlangeWidth, Closed("Cf", "Flange width"), Mm("r1,2 min"), Closed("r1,2 min"), .. loadsAndSpeeds,
            Name(), Name("shielded"), Name("vv"), Name("dd"),
            Mm("da min"), Mm("db max"), Mm("ra max"), Mm("rb max"), Grams, ClosedGrams,
        ], OpenName, ClosedNames);

    private static readonly Layout[] ExtraSmallFlanged =
    [
        Flanged(MiniatureLoadsAndSpeeds),
        Flanged(MiniatureSealedSpeeds),
        // Inch series: the flange's outside is the same open or shielded
        new("1.8", "Extra small and miniature ball bearings with flange",
        [
            Mm("d"), Mm("D"), FlangeOutside, Mm("B"), Closed("B"), FlangeWidth, Closed("Cf", "Flange width"),
            Mm("r1,2 min"), .. MiniatureLoadsAndSpeeds, Name(), Name("shielded"),
            Mm("da min"), Mm("db max"), Mm("ra max"), Grams, ClosedGrams,
        ], OpenName, ClosedNames),
    ];

    private static readonly Layout[] Angular =
    [
        new("3.1", "Single row angular contact ball bearings",
        [
            Mm("d"), Mm("D"), Mm("B"), Mm("r1,2 min"), Mm("r3,4 min"), .. Radial, Factor("f0"), .. TwoSpeeds, Mm("a"),
            Mm("da min"), Mm("Da max"), Mm("ra max"), Mass, Name(), Skip, Skip, Skip, Skip, Skip,
            Skip, Skip, Skip, Skip, Skip, Skip, Skip, Skip, Skip,
        ], OneName),
    ];

    private static readonly Layout[] DoubleRowAngular =
    [
        new("3.2", "Double row angular contact ball bearings",
        [
            .. Sizes, .. Radial,
            Speed("Limiting speed, grease"), Speed("Limiting speed, DDU seals"), Speed("Limiting speed, oil"),
            Name(), Name("zz"), Name("dd"), Mm("a0"), Mm("da min"), Mm("Da max"), Mm("ra max"), Mass,
        ], line => Present((line.Of("name"), 0), (line.Of("zz"), 1), (line.Of("dd"), 2))),
    ];

    private static readonly Layout[] SelfAligning =
    [
        new("4.1", "Self-aligning ball bearings",
        [
            .. Sizes, .. Radial, .. TwoSpeeds, Name(), Name("taper"), Mm("da min"), Mm("Da max"), Mm("ra max"),
            Factor("e"), Factor("Y2"), Factor("Y3"), Factor("Y0"), Mass,
        ], line => Present((line.Of("name"), 0), (line.Of("taper"), 1))),
    ];

    // The first designation is one of the ring arrangements; the columns after it name the others made
    private static readonly string[] Arrangements = ["NU", "NJ", "NUP", "N", "NF"];

    private static readonly Layout[] Cylindrical =
    [
        new("6.1", "Single row cylindrical roller bearings",
        [
            .. Sizes, Mm("r3,4 min"), Mm("F"), Mm("E"), .. Radial,
            Speed("Thermal speed rating"), Speed("Limiting speed, mechanical"), Speed("Limiting speed, grease"),
            Speed("Limiting speed, oil"), Name(), Skip, Skip,
            Name("NU"), Name("NJ"), Name("NUP"), Name("N"), Name("NF"),
            Mm("da min"), Mm("db min"), Mm("db max"), Mm("dc min"), Mm("dd min"), Mm("Da max"), Mm("Db max"), Mm("Db min"),
            Mm("ra max"), Mm("rb max"), Mass,
        ], CylindricalNames),
    ];

    private static readonly Layout[] Tapered =
    [
        new("8.1", "Single row tapered roller bearings",
        [
            Mm("d"), Mm("D"), Mm("T"), Mm("B"), Mm("C"), Mm("r1,2 min"), Mm("r3,4 min"), .. Radial, .. TwoSpeeds,
            Name(), new("figure", "series", "–", "ISO 355 dimension series"),
            Mm("da min"), Mm("db max"), Mm("Da max"), Mm("Da min"), Mm("Db min"), Mm("Sa min"), Mm("Sb min"),
            Mm("ra max"), Mm("rb max"), Mm("a"), Factor("e"), Factor("Y1"), Factor("Y0"), Mass,
        ], OneName),
    ];

    private static readonly Layout[] Spherical =
    [
        new("9.1", "Spherical roller bearings",
        [
            .. Sizes, .. Radial,
            Speed("Thermal speed rating"), Speed("Limiting speed, mechanical"), Speed("Limiting speed, grease"),
            Speed("Limiting speed, oil"), Name(), Name("taper"),
            Mm("da min"), Mm("da max"), Mm("Da max"), Mm("Da min"), Mm("ra max"),
            Factor("e"), Factor("Y2"), Factor("Y3"), Factor("Y0"), Mass,
        ], line => Present((line.Of("name"), 0), (line.Of("taper"), 1))),
    ];

    private static readonly Layout[] ThrustBall =
    [
        new("5.1", "Single direction thrust ball bearings",
        [
            Mm("d"), Mm("D"), Mm("H"), Skip, Skip, Mm("r1,2 min"), .. Thrust, .. TwoSpeeds, Name(), Skip, Skip,
            Mm("d1"), Mm("D1"), Skip, Skip, Skip, Skip, Skip, Mm("da min"), Mm("Da max"), Mm("ra max"), Mass, Skip, Skip,
        ], OneName),
    ];

    private static readonly Layout[] DoubleThrustBall =
    [
        new("5.3", "Double direction thrust ball bearings",
        [
            Mm("d"), Skip, Mm("D"), Mm("H"), Skip, Skip, Mm("r1,2 min"), Mm("r3,4 min"), .. Thrust, .. TwoSpeeds,
            Name(), Skip, Skip, Skip, Mm("D1"), Skip, Skip, Skip, Skip, Skip, Mm("B"), Skip, Skip, Skip,
            Mm("Da max"), Mm("ra max"), Mm("rb max"), Mass, Skip, Skip,
        ], OneName),
    ];

    private static readonly Layout[] ThrustCylindrical =
    [
        new("11.1", "Cylindrical roller thrust bearings",
        [
            Mm("d"), Mm("D"), Mm("H"), Mm("r1,2 min"), .. Thrust, .. TwoSpeeds, Name(),
            Mm("d1"), Mm("D1"), Mm("Dw"), Mm("B"), Mm("da min"), Mm("Da max"), Mm("ra max"), Mass,
        ], OneName),
    ];

    // NSK's B1 and B2 are not the shaft washer's height, SKF's B, so they keep their own names
    private static Layout SphericalThrust(Column[] sleeve) => new("13.1", "Spherical roller thrust bearings",
        [
            Mm("d"), Mm("D"), Mm("H"), Mm("r1,2 min"), .. Thrust, Speed("Limiting speed, oil"), Name(),
            Mm("d1"), Mm("D1"), Mm("B1"), Mm("B2"), Mm("C"), Mm("A"), .. sleeve, Mm("ra max"), Mass,
        ], OneName);

    private static readonly Layout[] ThrustSpherical =
    [
        SphericalThrust([Mm("ds1 max"), Mm("ds2 max"), Mm("da min"), Mm("Da max"), Mm("Db min")]),
        SphericalThrust([Mm("da min"), Mm("Da max")]),
    ];

    private static readonly (string Heading, Layout[] Layouts)[] Kinds =
    [
        ("SINGLE-ROW DEEP GROOVE BALL BEARINGS", DeepGroove),
        ("EXTRA SMALL BALL BEARINGS", ExtraSmall),
        ("DOUBLE-ROW ANGULAR CONTACT BALL BEARINGS", DoubleRowAngular),
        ("ANGULAR CONTACT BALL BEARINGS", Angular),
        ("SELF-ALIGNING BALL BEARINGS", SelfAligning),
        ("SINGLE-ROW CYLINDRICAL ROLLER BEARINGS", Cylindrical),
        ("SINGLE-ROW TAPERED ROLLER BEARINGS", Tapered),
        ("SPHERICAL ROLLER BEARINGS", Spherical),
        ("SINGLE-DIRECTION THRUST BALL BEARINGS", ThrustBall),
        ("DOUBLE-DIRECTION THRUST BALL BEARINGS", DoubleThrustBall),
        ("THRUST CYLINDRICAL ROLLER BEARINGS", ThrustCylindrical),
        ("THRUST SPHERICAL ROLLER BEARINGS", ThrustSpherical),
    ];

    /// <summary>One page's table lines. No tables and no problem: not a table page this reads.</summary>
    public static NskPage Read(int number, IReadOnlyList<TextCell> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var heading = cells.Where(c => c.Text.TrimStart().StartsWith('■')).Select(c => c.Text.TrimStart('■', ' ')).FirstOrDefault();
        if (heading is null)
        {
            return new NskPage([], null);
        }

        // The longest match first: "thrust spherical roller" is not "spherical roller"
        var kind = Kinds.Where(k => heading.StartsWith(k.Heading, StringComparison.OrdinalIgnoreCase)).FirstOrDefault();
        if (kind.Layouts is null || (heading.Contains("INCH", StringComparison.OrdinalIgnoreCase)))
        {
            return new NskPage([], null);
        }

        // Flanged bearings are under the same heading, told apart by the line beneath it
        var layouts = kind.Layouts == ExtraSmall && cells.Any(c => c.Text.Contains("With Flange", StringComparison.OrdinalIgnoreCase))
            ? ExtraSmallFlanged : kind.Layouts;

        // The table's lines are under the last words of its headings and over its notes. Those words are
        // "approx.", and "min." and "max." just beneath it
        var approx = cells.Where(c => c.Text is "approx.").Select(c => c.Y).ToList();
        if (approx.Count == 0)
        {
            return new NskPage([], null); // an introduction page under the same heading
        }

        var lowest = approx.Min();
        var top = cells.Where(c => c.Text is "approx." or "min." or "max." && c.Y > lowest - 30 && c.Y <= lowest).Min(c => c.Y);
        var notes = cells.Where(c => c.Y < top && NotesStart().IsMatch(c.Text)).Select(c => c.Y).DefaultIfEmpty(0).Max();
        var lines = cells.Where(c => c.Y < top - 2 && c.Y > notes + 2)
            .GroupBy(c => Math.Round(c.Y))
            .OrderByDescending(g => g.Key)
            .Select(g => Apart(Joined([.. g.OrderBy(c => c.Left)])))
            .Where(line => line.Count >= 8 && line.Count(c => Figure().IsMatch(c.Text)) >= 5)
            .ToList();
        if (lines.Count == 0)
        {
            return new NskPage([], null);
        }

        var columns = Columns(lines);
        var layout = layouts.FirstOrDefault(l => l.Columns.Length == columns.Count);
        if (layout is null)
        {
            return new NskPage([], string.Create(CultureInfo.InvariantCulture,
                $"page {number}: \"{heading}\" has {columns.Count} columns, expected {string.Join(" or ", layouts.Select(l => l.Columns.Length))}"));
        }

        return new NskPage([Table(number, layout, columns, lines)], null);
    }

    /// <summary>All the pages' tables, one table to a kind and set of columns.</summary>
    public static BearingCatalogue Gather(IEnumerable<CatalogueTable> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        return new BearingCatalogue([.. pages
            .GroupBy(t => (t.Section, Shape: string.Join('|', t.Columns.Select(c => c.Symbol + c.Unit))))
            .OrderBy(g => int.Parse(g.Key.Section.Split('.')[0], CultureInfo.InvariantCulture))
            .ThenBy(g => int.Parse(g.Key.Section.Split('.')[1], CultureInfo.InvariantCulture))
            .Select(g => new CatalogueTable(g.Key.Section, g.First().Title, g.First().Columns, [.. g.SelectMany(t => t.Rows)]))
            .Where(t => t.Rows.Count > 0)]);
    }

    // A designation's prefix is set apart from its number: "MR 31", "N 204", "HR 30302 J", "* 22212EAE4"
    private static List<TextCell> Joined(List<TextCell> line)
    {
        var joined = new List<TextCell>();
        foreach (var cell in line)
        {
            if (joined.Count > 0 && Prefix().IsMatch(joined[^1].Text) && cell.Left - joined[^1].Right < 14
                && cell.Text.Length > 0 && char.IsAsciiDigit(cell.Text[0]))
            {
                joined[^1] = joined[^1] with { Text = joined[^1].Text + " " + cell.Text, Right = cell.Right };
            }
            else
            {
                joined.Add(cell);
            }
        }

        return joined;
    }

    // Some columns are set as close as the space inside "19 000", so their cells come as one. These can be told
    // apart by what they say
    private static List<TextCell> Apart(List<TextCell> line)
    {
        var apart = new List<TextCell>();
        var named = false;
        foreach (var cell in line)
        {
            var pieces = Pieces(cell.Text, named);
            if (pieces.Length == 1)
            {
                apart.Add(cell);
            }
            else
            {
                // Each piece about where it falls in the cell, by its letters. Kept narrow: letters aren't all one
                // width, and a column's edges come from the cells that were never run together
                var letter = (cell.Right - cell.Left) / cell.Text.Length;
                var at = 0;
                foreach (var piece in pieces)
                {
                    var middle = cell.Left + ((at + (piece.Length / 2.0)) * letter);
                    apart.Add(cell with { Text = piece, Left = middle - (piece.Length * letter / 4), Right = middle + (piece.Length * letter / 4) });
                    at += piece.Length + 1;
                }
            }

            named |= ArrangedDesignation().IsMatch(cell.Text);
        }

        return apart;
    }

    // "named" is for cells right of the line's cylindrical designation, where the ring arrangements are
    private static string[] Pieces(string text, bool named)
    {
        var words = text.Split(' ');
        if (words.Length < 2)
        {
            return [text];
        }

        // "NU NJ NUP", and after the cage it stands against: "M, T, T7 NU NJ NUP"
        var marks = words.Length;
        while (marks > 0 && (words[marks - 1] is "—" || Arrangements.Contains(words[marks - 1])))
        {
            marks--;
        }

        if (marks == 0 || (named && words.Length - marks >= 2))
        {
            return marks == 0 ? words : [string.Join(' ', words[..marks]), .. words[marks..]];
        }

        // "NF 103", two figures such as "118.5 120", and "52417 X 54417 X"
        if ((named && words is ["N" or "NF", _] && Figure().IsMatch(words[1])) || TwoFigures().IsMatch(text))
        {
            return words;
        }

        return words.Length == 4 && TwoThrustNames().IsMatch(text)
            ? [words[0] + " " + words[1], words[2] + " " + words[3]]
            : [text];
    }

    // Cells that overlap across the page, on any line, are one column. So are two close neighbours that are
    // never both on a line: a dash set to one side of the figures of its column
    private static List<(double Left, double Right)> Columns(List<List<TextCell>> lines)
    {
        var columns = new List<(double Left, double Right, HashSet<int> Lines)>();
        foreach (var (cell, line) in lines.SelectMany((l, i) => l.Select(c => (c, i))).OrderBy(x => x.c.Left))
        {
            if (columns.Count > 0 && cell.Left <= columns[^1].Right - 0.5)
            {
                columns[^1] = (columns[^1].Left, Math.Max(columns[^1].Right, cell.Right), columns[^1].Lines);
                columns[^1].Lines.Add(line);
            }
            else
            {
                columns.Add((cell.Left, cell.Right, [line]));
            }
        }

        for (var i = columns.Count - 2; i >= 0; i--)
        {
            var (next, here) = (columns[i + 1], columns[i]);
            if (next.Left - here.Right < 4 && !here.Lines.Overlaps(next.Lines))
            {
                here.Lines.UnionWith(next.Lines);
                columns[i] = (here.Left, next.Right, here.Lines);
                columns.RemoveAt(i + 1);
            }
        }

        return [.. columns.Select(c => (c.Left, c.Right))];
    }

    private static CatalogueTable Table(int number, Layout layout, List<(double Left, double Right)> columns, List<List<TextCell>> lines)
    {
        // A closed bearing's figures take the place of the open one's, so they make no columns of their own
        var kept = layout.Columns.Select((c, i) => (c, i)).Where(x => x.c.Kind != "-" && !x.c.Closed).ToList();
        var first = kept.FindIndex(x => x.c.Symbol == "Designation");
        var rows = new List<CatalogueRow>();
        var bore = "";
        foreach (var line in lines)
        {
            var cells = new string[columns.Count];
            Array.Fill(cells, "");
            foreach (var cell in line)
            {
                var centre = (cell.Left + cell.Right) / 2;
                var at = columns.FindIndex(c => centre >= c.Left - 0.5 && centre <= c.Right + 0.5);
                if (at >= 0)
                {
                    cells[at] = cells[at].Length == 0 ? cell.Text : cells[at] + " " + cell.Text;
                }
            }

            // The bore is printed once for the sizes that share it
            bore = cells[0].Length > 0 ? cells[0] : bore;
            cells[0] = bore;
            if (bore.Length == 0)
            {
                continue;
            }

            var read = new Line(cells, layout.Columns);
            foreach (var (names, closed) in new[] { (layout.Names, false), (layout.Closed, true) })
            {
                var named = names?.Invoke(read).ToList() ?? [];
                if (named.Count == 0)
                {
                    continue;
                }

                var values = kept.Select(x =>
                {
                    var other = closed ? Array.FindIndex(layout.Columns, c => c.Closed && c.Symbol == x.c.Symbol) : -1;
                    var at = other >= 0 ? other : x.i;
                    return x.c.Kind == "name" || x.c.Symbol == "Designation" ? null : Value(x.c, cells[at]);
                }).ToArray();

                // A designation says which of the line's designation columns it came from
                rows.Add(new CatalogueRow(number,
                    [.. named.Select(d => new CatalogueDesignation(d.Item1, false, first + d.Item2))], values));
            }
        }

        return new CatalogueTable(layout.Section, layout.Title,
            [.. kept.Select(x => new CatalogueColumn(x.c.Symbol, x.c.Unit, x.c.Title))], rows);
    }

    private static string? Value(Column column, string text)
    {
        var value = Footnote().Replace(text, "").Trim().Trim('(', ')');
        if (value.Length == 0 || value is "—")
        {
            return null;
        }

        // Loads are printed in newtons and small bearings' masses in grams; the list and drawings give
        // kilonewtons and kilograms, as SKF's tables do
        if (column.Kind is "load" or "grams")
        {
            return double.TryParse(value.Replace(" ", "", StringComparison.Ordinal), NumberStyles.Float, CultureInfo.InvariantCulture,
                out var thousandths)
                ? (thousandths / 1000).ToString("0.######", CultureInfo.InvariantCulture)
                : null;
        }

        return value;
    }

    private static string Designation(string text)
    {
        var name = Footnote().Replace(Marks().Replace(text, ""), "").Trim();
        // Nothing made, or not a designation at all
        return name.Length < 2 || name is "—" || !name.Any(char.IsAsciiDigit) ? "" : name;
    }

    private static IEnumerable<(string, int)> Present(params (string Text, int Column)[] names) =>
        names.Select(n => (Designation(n.Text), n.Column)).Where(n => n.Item1.Length > 0);

    private static IEnumerable<(string, int)> OneName(Line line) => Present((line.Of("name"), 0));

    private static IEnumerable<(string, int)> OpenName(Line line) => Present((line.Of("name"), 0));

    // "MR 85 ZZ", with the sealed kinds' suffixes in columns of their own. Their number is the open bearing's,
    // or the shielded one's where none is made open
    private static List<(string, int)> ClosedNames(Line line)
    {
        var shielded = Designation(line.Of("shielded"));
        var suffix = line.Columns.Any(c => c.Kind == "suffix") ? Footnote().Replace(line.Of("suffix"), "").Trim() : "";
        var found = new List<(string, int)>();
        if (shielded.Length > 0)
        {
            found.Add((suffix.Length > 0 && suffix != "—" ? shielded + " " + suffix : shielded, 1));
        }

        var open = Designation(line.Of("name"));
        var number = open.Length > 0 ? open : ShieldSuffix().Replace(shielded, "");
        var column = 1;
        foreach (var kind in new[] { "vv", "dd" })
        {
            column++;
            if (number.Length > 0 && line.Columns.Any(c => c.Kind == kind)
                && Footnote().Replace(line.Of(kind), "").Trim() is var seal && SuffixOnly().IsMatch(seal))
            {
                found.Add((number + " " + seal, column));
            }
        }

        return found;
    }

    // "6200", with the columns after it saying which suffixes there are
    private static List<(string, int)> DeepGrooveNames(Line line)
    {
        var name = Designation(line.Of("name"));
        if (name.Length == 0)
        {
            return [];
        }

        var found = new List<(string, int)> { (name, 0) };
        var column = 0;
        foreach (var kind in new[] { "zz", "vv", "dd", "n", "nr" })
        {
            column++;
            if (line.Columns.Any(c => c.Kind == kind)
                && Footnote().Replace(line.Of(kind), "").Trim() is var suffix && SuffixOnly().IsMatch(suffix))
            {
                found.Add((name + suffix, column));
            }
        }

        return found;
    }

    private static List<(string, int)> CylindricalNames(Line line)
    {
        var name = Designation(line.Of("name"));
        if (name.Length == 0 || ArrangementOf().Match(name) is not { Success: true } first)
        {
            return name.Length == 0 ? [] : new() { (name, 0) };
        }

        // "NU204E": the ring arrangement, then what the others share with it
        var rest = name[first.Length..];
        var found = new List<(string, int)> { (name, 0) };
        found.AddRange(Arrangements
            .Where(a => a != first.Value.Trim() && line.Of(a).Trim() == a)
            .Select(a => (a + (first.Value.EndsWith(' ') ? " " : "") + rest, 0)));
        return found;
    }

    [GeneratedRegex(@"^(Note|Notes|Remark|Remarks)\b")]
    private static partial Regex NotesStart();

    [GeneratedRegex(@"^(—|\(?\d[\d ]*(\.\d+)?\)?)$")]
    private static partial Regex Figure();

    [GeneratedRegex(@"^(MR|MF|FR|F|R|N|HR|\*|✻|✽|∗)$")]
    private static partial Regex Prefix();

    // "N( )": a footnote's number, set as a superscript and read apart from its brackets
    [GeneratedRegex(@"\(\s*\d?\s*\)")]
    private static partial Regex Footnote();

    [GeneratedRegex(@"^[^A-Za-z0-9]+")]
    private static partial Regex Marks();

    [GeneratedRegex(@"^(ZZS?|VV|DDU?|NR?)$")]
    private static partial Regex SuffixOnly();

    // Two figures run together: a thousand's space is never after a decimal point or before one
    [GeneratedRegex(@"^(\d+\.\d+ \d+(\.\d+)?|\d+ \d+\.\d+)$")]
    private static partial Regex TwoFigures();

    [GeneratedRegex(@"^\d{5} X \d{5} X$")]
    private static partial Regex TwoThrustNames();

    [GeneratedRegex(@"^(NUP|NU|NJ|NF|N) ?\d")]
    private static partial Regex ArrangedDesignation();

    [GeneratedRegex(@" [A-Z]?ZZ[S1]?$")]
    private static partial Regex ShieldSuffix();

    [GeneratedRegex(@"^(NUP|NU|NJ|NF|N) ?")]
    private static partial Regex ArrangementOf();
}
