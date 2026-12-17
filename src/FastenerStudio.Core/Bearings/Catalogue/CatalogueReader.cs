using System.Globalization;
using System.Text.RegularExpressions;

namespace FastenerStudio.Core.Bearings.Catalogue;

/// <summary>
/// Turns the pages of the SKF rolling bearings catalogue into its product tables. A product page is headed with
/// its section number and title. Its table usually runs over two facing pages: designations, main dimensions
/// and ratings on the left, the other dimensions on the right, line for line.
/// </summary>
public static partial class CatalogueReader
{
    private const double HeadingBottom = 740.0; // the heading line is above this
    private const double RowMatch = 3.0;        // how close two facing lines are

    // 22 is a coating of other chapters' bearings; 23 to 25 are sleeves, lock nuts and washers, not bearings
    private static readonly int[] NotBearings = [22, 23, 24, 25];

    /// <summary>Columns after the mass that are not designations: how far after it, by section.</summary>
    private static readonly Dictionary<string, int[]> Extras = new()
    {
        ["1.3"] = [2], // the snap ring
        ["1.5"] = [2], // the snap ring
        ["2.7"] = [1], // the adapter sleeve
        ["4.2"] = [1], // the adapter sleeve
        ["6.1"] = [1], // another cage
        ["8.1"] = [1], // the ISO 355 dimension series
        ["8.2"] = [1], // the series
        ["8.7"] = [1], // the design variant
        ["8.8"] = [1],
        ["9.2"] = [1], // the adapter sleeve
        ["9.3"] = [1], // the withdrawal sleeve
        ["10.2"] = [1],
        ["10.3"] = [1],
    };

    private sealed record Sheet(IReadOnlyList<CatalogueColumn> Columns, List<(int Page, string?[] Values)> Rows);

    /// <param name="pageCount">Pages in the document.</param>
    /// <param name="page">Every word of a page (1-based), blank ones included.</param>
    /// <param name="read">Told the number of each page as it is done.</param>
    public static BearingCatalogue Read(int pageCount, Func<int, IReadOnlyList<PageWord>> page, Action<int>? read = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        var sheets = new List<(string Section, string Title, Sheet Sheet)>();
        for (var number = 1; number <= pageCount; number++)
        {
            read?.Invoke(number);
            var words = page(number);
            if (Heading(words) is not { } heading || NotBearings.Contains(Chapter(heading.Section))
                || TableReader.Read(words) is not { } left)
            {
                continue;
            }

            // The facing page belongs to this table unless it has a heading of its own
            Table? right = null;
            if (number < pageCount && page(number + 1) is var next && Heading(next) is null)
            {
                right = TableReader.Read(next);
            }

            foreach (var sheet in Sheets(number, left, right))
            {
                sheets.Add((heading.Section, heading.Title, sheet));
            }
        }

        return new BearingCatalogue([.. sheets
            .GroupBy(s => (s.Section, Shape: string.Join('|', s.Sheet.Columns.Select(c => c.Symbol + c.Unit))))
            .Select(g => Table(g.Key.Section, g.First().Title, g.First().Sheet.Columns, [.. g.SelectMany(s => s.Sheet.Rows)]))
            .Where(t => t.Rows.Count > 0)]);
    }

    /// <summary>"1.3", "Single row deep groove ball bearings with a snap ring groove"; null on other pages.</summary>
    public static (string Section, string Title)? Heading(IReadOnlyList<PageWord> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var top = words.Where(w => w.Y > HeadingBottom && w.X > 20 && w.Text.Trim().Length > 0).ToList();
        if (top.Where(w => w.X < 60 && SectionNumber().IsMatch(w.Text.Trim())).MaxBy(w => w.Y) is not { } start)
        {
            return null;
        }

        var title = string.Join(' ', top.Where(w => Math.Abs(w.Y - start.Y) < 2 && w.X > start.X)
            .OrderBy(w => w.X).Select(w => w.Text.Trim()));
        return title.Length > 0 && char.IsLetter(title[0]) ? (start.Text.Trim(), title) : null;
    }

    public static int Chapter(string section)
    {
        ArgumentNullException.ThrowIfNull(section);
        return int.Parse(section.Split('.')[0], CultureInfo.InvariantCulture);
    }

    private static List<Sheet> Sheets(int number, Table left, Table? right)
    {
        var symbols = Symbols(left);
        if (right is not null && symbols.SequenceEqual(Symbols(right)))
        {
            // The same columns: more of the same table, not the other half of each line
            return [.. Halves(number, left), .. Halves(number + 1, right)];
        }

        if (right is null || right.Columns.Count < 2 || Symbols(right)[0] != symbols[0])
        {
            return Halves(number, left);
        }

        var columns = left.Columns.Concat(right.Columns.Skip(1)).Select(Column).ToList();
        var rows = left.Rows.Select(row =>
        {
            var facing = right.Rows.Where(r => Math.Abs(r.Y - row.Y) <= RowMatch).MinBy(r => Math.Abs(r.Y - row.Y));
            var values = new string?[columns.Count];
            foreach (var (index, text) in row.Cells)
            {
                values[index] = text;
            }

            foreach (var (index, text) in facing?.Cells ?? new Dictionary<int, string>())
            {
                if (index > 0)
                {
                    values[left.Columns.Count + index - 1] = text;
                }
            }

            return (number, values);
        }).ToList();
        CarryBore(columns, rows);
        return [new Sheet(columns, rows)];
    }

    /// <summary>A page holding one table, or the same table twice side by side (needle roller inner rings).</summary>
    private static List<Sheet> Halves(int number, Table table)
    {
        var symbols = Symbols(table);
        var half = symbols.Count / 2;
        var twice = half > 2 && symbols.Count == half * 2 && symbols.Take(half).SequenceEqual(symbols.Skip(half));
        var width = twice ? half : symbols.Count;
        return [.. Enumerable.Range(0, twice ? 2 : 1).Select(side =>
        {
            var columns = table.Columns.Skip(side * width).Take(width).Select(Column).ToList();
            var rows = table.Rows
                .Select(row => (number, Enumerable.Range(side * width, width).Select(i => row.Cells.GetValueOrDefault(i)).ToArray()))
                .Where(r => r.Item2.Any(v => v is not null))
                .ToList();
            CarryBore(columns, rows);
            return new Sheet(columns, rows);
        })];
    }

    private static List<string> Symbols(Table table) => [.. table.Columns.Select(c => Column(c).Symbol)];

    private static CatalogueColumn Column(TableColumn column) =>
        // Some headings carry invisible separators after the letters
        new(Footnote().Replace(string.Concat(column.Symbol.Where(c => !char.IsControl(c))), ""), column.Unit, column.Title);

    /// <summary>
    /// The first column is printed only where it changes. In the inch shaft tables it is printed as a pair of
    /// lines, the inches and then the millimetres, which both bearings of the pair share.
    /// </summary>
    private static void CarryBore(List<CatalogueColumn> columns, List<(int Page, string?[] Values)> rows)
    {
        if (columns.Count == 0)
        {
            return;
        }

        if (columns[0].Unit == "in")
        {
            for (var i = 0; i < rows.Count; i++)
            {
                if (Inches(rows[i].Values[0]) is { } inches)
                {
                    var next = i + 1 < rows.Count ? TableReader.Number(rows[i + 1].Values[0]) : null;
                    var mm = next is { } value && Math.Abs(value - (inches * 25.4)) < 0.05
                        ? rows[i + 1].Values[0]
                        : (inches * 25.4).ToString("0.###", CultureInfo.InvariantCulture).Replace('.', ',');
                    rows[i].Values[0] = mm;
                    if (next is { } same && Math.Abs(same - (inches * 25.4)) < 0.05)
                    {
                        i++;
                    }
                }
            }
        }

        // "cont." carries a size over from the page before: left empty here, filled when the pages are joined
        foreach (var row in rows.Where(r => r.Values[0]?.StartsWith("cont", StringComparison.OrdinalIgnoreCase) == true))
        {
            row.Values[0] = null;
        }

        CarryDown(rows);
    }

    private static void CarryDown(IEnumerable<(int Page, string?[] Values)> rows)
    {
        string? last = null;
        foreach (var row in rows)
        {
            row.Values[0] ??= last;
            last = row.Values[0];
        }
    }

    /// <summary>"1" = 1, "1 3 /16" = 1.1875, "3/4" = 0.75. Millimetres ("25,4") are not inches: null.</summary>
    private static double? Inches(string? text)
    {
        if (text is null || InchSize().Match(text) is not { Success: true } match)
        {
            return null;
        }

        double Part(string name) => match.Groups[name].Success
            ? double.Parse(match.Groups[name].Value, CultureInfo.InvariantCulture)
            : 0;
        var inches = Part("whole") + (Part("under") > 0 ? Part("over") / Part("under") : 0);
        return inches is > 0 and < 20 ? inches : null;
    }

    private static CatalogueTable Table(
        string section, string title, IReadOnlyList<CatalogueColumn> columns, List<(int Page, string?[] Values)> rows)
    {
        CarryDown(rows);
        var mass = -1;
        for (var i = 0; i < columns.Count; i++)
        {
            if (columns[i].Unit is "kg" or "g" && (mass < 0 || i == mass + 1))
            {
                mass = i;
            }
        }

        var extras = Extras.GetValueOrDefault(section) ?? [];
        var named = mass < 0 ? [] : Enumerable.Range(mass + 1, columns.Count - mass - 1)
            .TakeWhile(i => columns[i].Unit is "–" or "-" or "kg" or "g")
            .Where(i => !extras.Contains(i - mass - 1))
            .ToList();

        var bearings = rows.Select(row => new CatalogueRow(
                row.Page,
                [.. named.SelectMany(i => Designations(section, row.Values[i], i))],
                row.Values))
            .Where(r => r.Designations.Count > 0)
            .ToList();
        return new CatalogueTable(section, title, columns, bearings);
    }

    /// <summary>The bearings named in one cell: usually one, two for a pair of cam rollers.</summary>
    private static IEnumerable<CatalogueDesignation> Designations(string section, string? text, int column)
    {
        if (text is null || text.Contains("skf.com", StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        // The catalogue's hyphens are often soft ones, which nobody can type into a search
        text = text.Replace('\u00AD', '-');
        var parts = section == "14.2" ? CamRollerPair().Split(text) : [text];
        foreach (var part in parts)
        {
            var popular = part.Contains('▶', StringComparison.Ordinal);
            var name = FootnoteAtEnd().Replace(part.Replace("▶", "", StringComparison.Ordinal), "").Trim();
            if (section is "5.2" or "5.4")
            {
                name = SeatWasher().Replace(name, "");
            }

            // Every designation has a figure in it; a lone dash or a word of the heading doesn't
            if (name.Length >= 2 && name.Any(char.IsDigit))
            {
                yield return new CatalogueDesignation(name, popular, column);
            }
        }
    }

    [GeneratedRegex(@"^\d{1,2}\.\d{1,2}$")]
    private static partial Regex SectionNumber();

    [GeneratedRegex(@"\d\)")]
    private static partial Regex Footnote();

    [GeneratedRegex(@"\s*\d\)$")]
    private static partial Regex FootnoteAtEnd();

    [GeneratedRegex(@"\s+(?=▶?\s*3\d{5}\b)")]
    private static partial Regex CamRollerPair();

    // "53201 U 201": the bearing, then the seat washer that goes with it
    [GeneratedRegex(@"\s+U\s?\d{3}$")]
    private static partial Regex SeatWasher();

    [GeneratedRegex(@"^(?:(?<whole>\d{1,2})(?:\s+(?<over>\d{1,2})\s*/\s*(?<under>\d{1,2}))?|(?<over>\d{1,2})\s*/\s*(?<under>\d{1,2}))$")]
    private static partial Regex InchSize();
}
