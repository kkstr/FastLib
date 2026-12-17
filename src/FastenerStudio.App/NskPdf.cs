using System.Text;
using FastenerStudio.Core.Bearings.Catalogue;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace FastenerStudio.App;

/// <summary>
/// The "--read-nsk" command: reads the owner's copy of NSK's catalogue into the CSV that builds carry
/// (data\nsk-catalogue.csv). Its figures are never part of the repository.
/// </summary>
internal static class NskPdf
{
    public static void Read(string pdf, string csv)
    {
        var tables = new List<CatalogueTable>();
        using (var document = PdfDocument.Open(pdf))
        {
            for (var number = 1; number <= document.NumberOfPages; number++)
            {
                var page = NskReader.Read(number, Cells(document.GetPage(number)));
                tables.AddRange(page.Tables);
                if (page.Problem is { } problem)
                {
                    Console.WriteLine("Left out: " + problem);
                }
            }
        }

        var catalogue = NskReader.Gather(tables);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(csv))!);
        // With a byte order mark, so a spreadsheet shows the catalogue's symbols
        using (var file = new StreamWriter(csv, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)))
        {
            CatalogueCsv.Write(catalogue, file);
        }

        foreach (var table in catalogue.Tables)
        {
            Console.WriteLine($"{table.Section,-5} {table.Rows.Sum(r => r.Designations.Count),6}  {table.Title}");
        }

        Console.WriteLine($"{catalogue.Count()} bearings written to {Path.GetFullPath(csv)}");
    }

    // The catalogue draws much of its text twice over, so one of each letter is kept; letters close together on
    // a line are then one cell. It lines figures up with white letters ("05.8" reads 5.8), which are left out
    private static List<TextCell> Cells(Page page)
    {
        var letters = Once(page.Letters.Where(l => l.Value.Trim().Length > 0 && !IsWhite(l)));
        var cells = new List<TextCell>();
        foreach (var (height, line) in Lines(letters))
        {
            var first = cells.Count;
            foreach (var letter in line.OrderBy(l => l.StartBaseLine.X))
            {
                var (from, to) = (letter.StartBaseLine.X, letter.EndBaseLine.X);
                if (cells.Count > first && from - cells[^1].Right < 3.2)
                {
                    var space = from - cells[^1].Right > 0.9 ? " " : "";
                    cells[^1] = cells[^1] with { Text = cells[^1].Text + space + letter.Value, Right = Math.Max(cells[^1].Right, to) };
                }
                else
                {
                    cells.Add(new TextCell(letter.Value, from, to, height));
                }
            }
        }

        return cells;
    }

    // In the tables' small type the two halves of a spread, and a dash among figures, can sit a third of a point
    // off: letters that close in height are one line. Larger type (headings, and the thumb tabs that sit 1.3
    // points from them) is taken as it falls
    private static IEnumerable<(double Height, IEnumerable<Letter> Letters)> Lines(List<Letter> letters)
    {
        foreach (var large in letters.Where(l => l.PointSize >= 9).GroupBy(l => Math.Round(l.StartBaseLine.Y)))
        {
            yield return (large.Key, large);
        }

        var line = new List<Letter>();
        foreach (var letter in letters.Where(l => l.PointSize < 9).OrderByDescending(l => l.StartBaseLine.Y))
        {
            if (line.Count > 0 && line[0].StartBaseLine.Y - letter.StartBaseLine.Y > 0.9)
            {
                yield return (line[0].StartBaseLine.Y, line);
                line = [];
            }

            line.Add(letter);
        }

        if (line.Count > 0)
        {
            yield return (line[0].StartBaseLine.Y, line);
        }
    }

    // A letter is the same one drawn again if it is all but on top of it. (Rounding the positions and comparing
    // them isn't enough: two copies either side of a half point both stay, and "ZZ1" reads "ZZZ1")
    private static List<Letter> Once(IEnumerable<Letter> letters)
    {
        var kept = new List<Letter>();
        var at = new Dictionary<(string Value, int X, int Y), List<Letter>>();
        foreach (var letter in letters)
        {
            var (x, y) = ((int)Math.Floor(letter.StartBaseLine.X), (int)Math.Floor(letter.StartBaseLine.Y));
            var again = false;
            for (var dx = -1; dx <= 1 && !again; dx++)
            {
                for (var dy = -1; dy <= 1 && !again; dy++)
                {
                    again = at.TryGetValue((letter.Value, x + dx, y + dy), out var near)
                        && near.Exists(n => Math.Abs(n.StartBaseLine.X - letter.StartBaseLine.X) < 0.6
                            && Math.Abs(n.StartBaseLine.Y - letter.StartBaseLine.Y) < 0.6);
                }
            }

            if (again)
            {
                continue;
            }

            if (!at.TryGetValue((letter.Value, x, y), out var here))
            {
                at[(letter.Value, x, y)] = here = [];
            }

            here.Add(letter);
            kept.Add(letter);
        }

        return kept;
    }

    private static bool IsWhite(Letter letter) =>
        letter.FillColor?.ToRGBValues() is var (red, green, blue) && red > 0.98 && green > 0.98 && blue > 0.98;
}
