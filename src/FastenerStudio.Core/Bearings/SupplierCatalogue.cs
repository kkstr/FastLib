using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FastenerStudio.Core.Bearings;

/// <summary>What a supplier's catalogue says about one designation. Null = left blank in the file.</summary>
public sealed record BearingRating(string Designation, string? OrderCode, double? DynamicKn, double? StaticKn,
    double? ReferenceRpm, double? LimitingRpm, double? MassKg)
{
    public bool HasData => OrderCode is not null || DynamicKn is not null || StaticKn is not null
        || ReferenceRpm is not null || LimitingRpm is not null || MassKg is not null;
}

/// <summary>
/// The owner's own copy of a supplier's catalogue figures, as a CSV file that can be filled in with Excel.
/// The program ships no supplier data: it only writes the list of designations to fill in.
/// </summary>
public sealed partial class SupplierCatalogue
{
    private const string DesignationColumn = "designation";
    private static readonly string[] Columns =
        [DesignationColumn, "order_code", "type", "d_mm", "D_mm", "B_mm", "C_kN", "C0_kN", "reference_rpm", "limiting_rpm", "mass_kg"];

    private static readonly char[] Separators = [',', ';', '\t'];

    private readonly Dictionary<string, BearingRating> _ratings;

    private SupplierCatalogue(Dictionary<string, BearingRating> ratings, IReadOnlyList<string> problems)
    {
        _ratings = ratings;
        Problems = problems;
    }

    public static SupplierCatalogue Empty { get; } = new([], []);

    /// <summary>Stands for a file that is there but could not be read.</summary>
    public static SupplierCatalogue Unreadable(string why) => new([], [why]);

    /// <summary>Rows that couldn't be used, so a typing mistake is not silently ignored.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>Designations with at least one figure filled in.</summary>
    public int Count => _ratings.Count;

    /// <summary>Spaces and case don't matter: "NU 204" finds "nu204".</summary>
    public BearingRating? Find(string designation) => _ratings.GetValueOrDefault(Key(designation));

    public static SupplierCatalogue Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lines = text.TrimStart('﻿').Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        var ratings = new Dictionary<string, BearingRating>();
        var problems = new List<string>();
        var headerIndex = lines.FindIndex(l => l.Trim().Length > 0);
        if (headerIndex < 0)
        {
            return new(ratings, ["The file is empty."]);
        }

        var separator = Separators.MaxBy(c => lines[headerIndex].Count(x => x == c));
        var header = Split(lines[headerIndex], separator).Select(h => h.Trim().ToUpperInvariant()).ToList();
        if (!header.Contains(DesignationColumn.ToUpperInvariant()))
        {
            return new(ratings, [$"The first row needs a column called \"{DesignationColumn}\"."]);
        }

        for (var i = headerIndex + 1; i < lines.Count; i++)
        {
            var cells = Split(lines[i], separator);
            string Cell(string column)
            {
                var at = header.IndexOf(column.ToUpperInvariant());
                return at >= 0 && at < cells.Count ? cells[at].Trim() : "";
            }

            var designation = Cell(DesignationColumn);
            if (designation.Length == 0)
            {
                continue;
            }

            var row = i + 1;
            double? Value(string column)
            {
                var cell = Cell(column).Replace(" ", "", StringComparison.Ordinal);
                if (cell.Length == 0)
                {
                    return null;
                }

                // A comma is only a thousands separator: "12,7" must not turn into 127.
                if (cell.Contains(',', StringComparison.Ordinal) && !Thousands().IsMatch(cell))
                {
                    problems.Add($"Row {row} ({designation}), {column}: use a point for decimals, not \"{cell}\".");
                    return null;
                }

                if (double.TryParse(cell.Replace(",", "", StringComparison.Ordinal), NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out var v) && v > 0 && double.IsFinite(v))
                {
                    return v;
                }

                problems.Add($"Row {row} ({designation}), {column}: \"{cell}\" is not a positive number.");
                return null;
            }

            var order = Cell("order_code");
            var rating = new BearingRating(designation, order.Length > 0 ? order : null,
                Value("C_kN"), Value("C0_kN"), Value("reference_rpm"), Value("limiting_rpm"), Value("mass_kg"));
            if (rating.HasData && !ratings.TryAdd(Key(designation), rating))
            {
                problems.Add($"Row {row}: {designation} is already listed further up; this row was ignored.");
            }
        }

        return new(ratings, problems);
    }

    /// <summary>A blank file to fill in: one row for every designation the program can build for this
    /// supplier, with its ISO dimensions for reference (they are not read back).</summary>
    public static string Template(BearingSupplier supplier)
    {
        ArgumentNullException.ThrowIfNull(supplier);
        var text = new StringBuilder().AppendJoin(',', Columns).Append("\r\n");
        foreach (var type in BearingData.Types)
        {
            foreach (var series in type.Series)
            {
                foreach (var closure in supplier.ClosuresFor(type))
                {
                    foreach (var size in series.Sizes)
                    {
                        text.Append(CultureInfo.InvariantCulture,
                            $"{supplier.Designation(type, series, size.BoreCode, closure)},,{type.Id},{size.Bore},{size.Outside},{size.Width},,,,,\r\n");
                    }
                }
            }
        }

        return text.ToString();
    }

    private static string Key(string designation) =>
        designation.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();

    private static List<string> Split(string line, char separator)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted && c == '"' && i + 1 < line.Length && line[i + 1] == '"')
            {
                cell.Append('"');
                i++;
            }
            else if (c == '"')
            {
                quoted = !quoted;
            }
            else if (c == separator && !quoted)
            {
                cells.Add(cell.ToString());
                cell.Clear();
            }
            else
            {
                cell.Append(c);
            }
        }

        cells.Add(cell.ToString());
        return cells;
    }

    [GeneratedRegex(@"^\d{1,3}(,\d{3})+(\.\d+)?$")]
    private static partial Regex Thousands();
}
