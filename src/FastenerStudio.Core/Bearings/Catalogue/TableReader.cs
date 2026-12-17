using System.Globalization;
using System.Text.RegularExpressions;

namespace FastenerStudio.Core.Bearings.Catalogue;

/// <summary>A word printed on a catalogue page. X and Y are its left end and baseline, in points from the
/// bottom left.</summary>
public sealed record PageWord(string Text, double X, double Y);

/// <summary>One column of a product table: where it starts, its unit, and the symbol printed above it
/// (e.g. "d1", "r1,2 min", "C0"; empty for a text column). Title is every word above it.</summary>
public sealed record TableColumn(double X, string Unit, string Symbol, string Title);

/// <summary>One printed line of a table: the text of each column that has any, by column index.</summary>
public sealed record TableRow(double Y, IReadOnlyDictionary<int, string> Cells);

public sealed record Table(IReadOnlyList<TableColumn> Columns, IReadOnlyList<TableRow> Rows);

/// <summary>
/// Reads the product table on one page of the SKF rolling bearings catalogue. Every table has a units line
/// ("mm   kN   r/min ..."): a unit is printed where a group of columns starts, and the other columns have a
/// blank word there. The column's symbol is above and the figures below, left-aligned. Nothing about any one
/// table is assumed beyond that. Give it every word of the page, blank ones included.
/// </summary>
public static partial class TableReader
{
    private const double SameLine = 2.0;
    private const double SymbolBand = 30.0;  // the symbol and min / max rows above the units
    private const double TitleBand = 62.0;   // and the words above those
    private const double Slack = 4.0;        // how far left of its unit a figure or bullet may start
    private const double LeftMargin = 20.0;  // the tables are printed between these
    private const double RightMargin = 560.0;

    private static readonly string[] Units = ["mm", "kN", "r/min", "kg", "g", "–", "-", "in", "lbf", "lb", "°", "Nm", "m/s2", "N", "W", "mm/in."];

    // Tables of inch bearings give each size in millimetres with the inches (written with a point) underneath
    private const string Inch = "mm/in.";

    public static Table? Read(IReadOnlyList<PageWord> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        // The section number on the thumb tab ("5.1") at the edge of the page. Inch sizes can look just like it
        words = [.. words.Where(w => !(w.X is < LeftMargin or > RightMargin && ThumbTab().IsMatch(w.Text.Trim())))];
        var lines = Lines(words);

        // The units line: the highest one that is mostly units and starts with a length
        var units = lines.FirstOrDefault(l => Printed(l) is { Count: > 0 } printed && printed[0].Text.Trim() is "mm" or "in" or Inch
            && printed.Count(w => Units.Contains(w.Text.Trim())) * 10 >= printed.Count * 8 && l.Count >= 2);
        if (units is null)
        {
            return null;
        }

        var unitY = units[0].Y;
        var starts = ColumnStarts(units, words.Where(w => w.Y > unitY + SameLine && w.Y <= unitY + SymbolBand));
        var unit = "";
        var mass = Mass(units);
        var columns = starts.Select((x, i) =>
        {
            var right = i + 1 < starts.Count ? starts[i + 1] : double.MaxValue;
            bool Here(PageWord w) => w.X >= x - Slack && w.X < right - Slack && w.Text.Trim().Length > 0;
            unit = units.FirstOrDefault(Here)?.Text.Trim() ?? unit;
            var above = words.Where(w => Here(w) && w.Y > unitY + SameLine).ToList();
            // Over the designations are only words of their heading
            var symbol = x > mass && unit is "–" or "-" ? "" : Symbol(above.Where(w => w.Y <= unitY + SymbolBand));
            return new TableColumn(x, unit, symbol,
                string.Join(" ", Lines(above.Where(w => w.Y <= unitY + TitleBand)).SelectMany(l => l).Select(w => w.Text.Trim())));
        }).ToList();

        var rows = new List<TableRow>();
        foreach (var line in lines.Where(l => l[0].Y < unitY - SameLine))
        {
            var cells = new SortedDictionary<int, string>();
            foreach (var word in line)
            {
                var text = word.Text.Trim().TrimStart('•', '*').Trim();
                var column = starts.FindLastIndex(x => word.X >= x - Slack);
                if (text.Length > 0 && column >= 0)
                {
                    cells[column] = cells.TryGetValue(column, out var earlier) ? earlier + " " + text : text;
                }
            }

            // A table line has a figure in one of its first three columns; footnotes don't
            var inches = columns.Count > 0 && columns[0].Unit == Inch && cells.Any(c => c.Key <= 2 && c.Value.Contains('.', StringComparison.Ordinal));
            if (!inches && cells.Any(c => c.Key <= 2 && Number(c.Value) is not null))
            {
                rows.Add(new TableRow(line[0].Y, cells));
            }
        }

        return new Table(columns, rows);
    }

    private static List<PageWord> Printed(List<PageWord> line) => [.. line.Where(w => w.Text.Trim().Length > 0)];

    /// <summary>Where the columns start: every word of the units line (blank ones too), plus any symbol
    /// without one. A subscript sits just right of its letter, so it starts no column of its own. Past the mass
    /// column come the designations, under headings of several words ("open on both sides"), so there only the
    /// units line counts.</summary>
    private static List<double> ColumnStarts(List<PageWord> units, IEnumerable<PageWord> symbols)
    {
        const double closest = 11;
        var starts = new List<double>();
        var mass = Mass(units);
        var heads = symbols.Where(w => w.Text.Trim().Length > 0 && !(w.X > mass + closest)).OrderBy(w => w.X);
        // Words close together mark one column (a bullet's place, the text after it, a subscript): take the first
        var previous = double.MinValue;
        foreach (var x in units.Select(w => w.X).Concat(heads.Select(w => w.X)).Order())
        {
            if (x - previous >= closest)
            {
                starts.Add(x);
            }

            previous = x;
        }

        return starts;
    }

    /// <summary>Where the mass column starts, on the pages that have one.</summary>
    private static double? Mass(List<PageWord> units) => units.LastOrDefault(w => w.Text.Trim() is "kg" or "g")?.X;

    /// <summary>"130 000" = 130000, "0,54" = 0.54; null for "–" or any text.</summary>
    public static double? Number(string? text)
    {
        if (text is null || !NumberPattern().IsMatch(text.Trim()))
        {
            return null;
        }

        var plain = text.Replace(" ", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal)
            .Replace(',', '.');
        return double.TryParse(plain, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    [GeneratedRegex(@"^\d{1,3}([  ]\d{3})*([,.]\d+)?$|^\d+([,.]\d+)?$")]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"^\d{1,2}\.\d{1,2}$")]
    private static partial Regex ThumbTab();

    /// <summary>Words grouped into printed lines, top first, each left to right.</summary>
    private static List<List<PageWord>> Lines(IEnumerable<PageWord> words)
    {
        var lines = new List<List<PageWord>>();
        foreach (var word in words.OrderByDescending(w => w.Y).ThenBy(w => w.X))
        {
            if (lines.Count == 0 || lines[^1][0].Y - word.Y > SameLine)
            {
                lines.Add([]);
            }

            lines[^1].Add(word);
        }

        foreach (var line in lines)
        {
            line.Sort((a, b) => a.X.CompareTo(b.X));
        }

        return lines;
    }

    /// <summary>A letter and its subscript are separate words: "d" over "1", "C" over "0". "min" / "max"
    /// sit on their own line below.</summary>
    private static string Symbol(IEnumerable<PageWord> band)
    {
        var words = band.Where(w => w.Text.Trim().Length > 0 && w.Text is not ("≈" or "~")).ToList();
        var limit = words.FirstOrDefault(w => w.Text is "min" or "max" or "min." or "max.")?.Text.TrimEnd('.');
        var symbol = string.Concat(words.Where(w => w.Text is not ("min" or "max" or "min." or "max."))
            .OrderBy(w => w.X).Select(w => w.Text.Trim()));
        return limit is null ? symbol : $"{symbol} {limit}";
    }
}
