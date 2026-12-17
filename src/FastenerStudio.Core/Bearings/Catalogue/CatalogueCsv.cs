using System.Globalization;
using System.Text;

namespace FastenerStudio.Core.Bearings.Catalogue;

/// <summary>
/// The catalogue as a CSV file, which is how it is kept once read. Each table is a "table" line (section,
/// title, number of columns), a "symbol", "unit" and "heading" line, then its printed lines: PDF page, the
/// bearings named on it, and the figure under each column. A bearing is "column:designation", with "▶" before a
/// popular one, and "|" between two.
/// </summary>
public static class CatalogueCsv
{
    private const char Popular = '▶';

    public static void Write(BearingCatalogue catalogue, TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(catalogue);
        ArgumentNullException.ThrowIfNull(writer);
        foreach (var table in catalogue.Tables)
        {
            Line(writer, ["table", table.Section, table.Title, table.Columns.Count.ToString(CultureInfo.InvariantCulture)]);
            Line(writer, ["symbol", "", .. table.Columns.Select(c => c.Symbol)]);
            Line(writer, ["unit", "", .. table.Columns.Select(c => c.Unit)]);
            Line(writer, ["heading", "", .. table.Columns.Select(c => c.Title)]);
            foreach (var row in table.Rows)
            {
                var names = string.Join('|', row.Designations.Select(d =>
                    string.Create(CultureInfo.InvariantCulture, $"{d.Column}:{(d.Popular ? "▶" : "")}{d.Name}")));
                Line(writer, [row.Page.ToString(CultureInfo.InvariantCulture), names, .. row.Values.Select(v => v ?? "")]);
            }
        }
    }

    /// <exception cref="FormatException">The text is not a catalogue written by <see cref="Write"/>.</exception>
    public static BearingCatalogue Read(TextReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var tables = new List<CatalogueTable>();
        using var lines = Records(reader).GetEnumerator();
        List<CatalogueRow>? rows = null;
        var width = 0;
        while (lines.MoveNext())
        {
            var line = lines.Current;
            if (line[0] == "table")
            {
                if (line.Count < 4)
                {
                    throw Bad("a table without its title and column count");
                }

                width = Number(line[3]);
                var symbols = Heading(lines, "symbol", width);
                var units = Heading(lines, "unit", width);
                var titles = Heading(lines, "heading", width);
                rows = [];
                tables.Add(new CatalogueTable(line[1], line[2],
                    [.. Enumerable.Range(0, width).Select(i => new CatalogueColumn(symbols[i], units[i], titles[i]))], rows));
            }
            else if (rows is null)
            {
                throw Bad("it doesn't start with a table");
            }
            else if (line.Exists(cell => cell.Length > 0)) // a spreadsheet leaves lines of commas at the end
            {
                var values = Enumerable.Range(2, width)
                    .Select(i => i < line.Count && line[i].Length > 0 ? line[i] : null)
                    .ToArray();
                rows.Add(new CatalogueRow(Number(line[0]), Names(line.Count > 1 ? line[1] : "", width), values));
            }
        }

        return new BearingCatalogue(tables);
    }

    private static FormatException Bad(string why) => new($"Not a catalogue file: {why}.");

    private static int Number(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw Bad($"\"{text}\" is not a number");

    private static List<string> Heading(IEnumerator<List<string>> lines, string kind, int width)
    {
        if (!lines.MoveNext() || lines.Current[0] != kind || lines.Current.Count < width + 2)
        {
            throw Bad($"a table's \"{kind}\" line is missing or short");
        }

        return lines.Current.GetRange(2, width);
    }

    private static List<CatalogueDesignation> Names(string cell, int width) =>
        [.. cell.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(part =>
        {
            var colon = part.IndexOf(':', StringComparison.Ordinal);
            var column = colon > 0 ? Number(part[..colon]) : -1;
            if (column < 0 || column >= width)
            {
                throw Bad($"\"{part}\" names no column");
            }

            var name = part[(colon + 1)..];
            return name.StartsWith(Popular)
                ? new CatalogueDesignation(name[1..], true, column)
                : new CatalogueDesignation(name, false, column);
        })];

    private static void Line(TextWriter writer, IReadOnlyList<string> cells)
    {
        for (var i = 0; i < cells.Count; i++)
        {
            if (i > 0)
            {
                writer.Write(',');
            }

            var cell = cells[i];
            if (cell.AsSpan().IndexOfAny(",\"\r\n") < 0)
            {
                writer.Write(cell);
            }
            else
            {
                writer.Write('"');
                writer.Write(cell.Replace("\"", "\"\"", StringComparison.Ordinal));
                writer.Write('"');
            }
        }

        writer.Write("\r\n");
    }

    /// <summary>The lines of the file, each split into its cells. A quoted cell may hold commas and line ends.</summary>
    private static IEnumerable<List<string>> Records(TextReader reader)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        int next;
        while ((next = reader.Read()) >= 0)
        {
            var c = (char)next;
            if (quoted)
            {
                if (c != '"')
                {
                    cell.Append(c);
                }
                else if (reader.Peek() == '"')
                {
                    cell.Append((char)reader.Read());
                }
                else
                {
                    quoted = false;
                }
            }
            else if (c == '"' && cell.Length == 0)
            {
                quoted = true;
            }
            else if (c == ',')
            {
                cells.Add(cell.ToString());
                cell.Clear();
            }
            else if (c == '\n')
            {
                cells.Add(cell.ToString());
                cell.Clear();
                yield return cells;
                cells = [];
            }
            else if (c != '\r')
            {
                cell.Append(c);
            }
        }

        if (quoted)
        {
            throw Bad("it ends inside quotes");
        }

        if (cells.Count > 0 || cell.Length > 0)
        {
            cells.Add(cell.ToString());
            yield return cells;
        }
    }
}
