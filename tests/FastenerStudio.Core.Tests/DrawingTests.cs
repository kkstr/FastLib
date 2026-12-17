using System.Globalization;
using System.Text.RegularExpressions;
using FastenerStudio.Core.Bearings;
using FastenerStudio.Core.Bearings.Catalogue;
using FastenerStudio.Core.Drawing;
using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Profiles;

namespace FastenerStudio.Core.Tests;

public class DrawingTests
{
    private static readonly Regex Points = new(@"[ML](-?[\d.]+) (-?[\d.]+)", RegexOptions.Compiled);

    /// <summary>Everything drawn must be on the sheet, and the part clear of the template's blocks.</summary>
    private static void AssertOnSheet(DrawingSheet sheet, string what)
    {
        foreach (var path in sheet.Paths)
        {
            Assert.DoesNotContain("NaN", path.Data, StringComparison.Ordinal);
            foreach (Match m in Points.Matches(path.Data))
            {
                var x = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                var y = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                Assert.True(x >= 4 && x <= sheet.Width - 4 && y >= 4 && y <= sheet.Height - 4, $"{what}: {path.Style} at {x}, {y}");
                if (path.Style is LineStyle.Visible or LineStyle.Hidden or LineStyle.Section or LineStyle.Arrow)
                {
                    // Below the header, above the box over the title
                    Assert.True(y < 223 && (y > 26.2 || x > 320), $"{what}: {path.Style} in a title block at {x}, {y}");
                }
            }
        }

        foreach (var text in sheet.Texts)
        {
            Assert.True(text.X >= 4 && text.X <= sheet.Width - 4 && text.Y >= 4 && text.Y <= sheet.Height - 2,
                $"{what}: \"{text.Text}\" at {text.X}, {text.Y}");
        }
    }

    [Fact]
    public void EveryFastenerTypeAndSizeHasADrawingOnTheSheet()
    {
        var drawn = 0;
        foreach (var type in FastenerTypes.All)
        {
            foreach (var size in FastenerTypes.SizesFor(type))
            {
                var e = FastenerCatalog.Evaluate(new FastenerRequest(type.Id, size.Label));
                if (!e.IsValid)
                {
                    continue; // e.g. the default length doesn't suit a bolt
                }

                var sheet = FastenerDrawing.Build(e);
                AssertOnSheet(sheet, e.FileStem);
                Assert.Contains(sheet.Texts, t => t.Text == e.FileStem);
                drawn++;
            }
        }

        Assert.True(drawn > 290, $"only {drawn} drawn");
    }

    [Theory]
    [InlineData("iso4014", "M12", 80, "80")]
    [InlineData("iso4762", "M8", 25, "s 6")]
    [InlineData("iso10642", "M8", 25, "25")]
    [InlineData("iso4032", "M10", null, "s 16")]
    [InlineData("iso7089", "M10", null, "d2 20")]
    [InlineData("iso2338", "8", 30, "l 30")]
    public void DimensionsComeFromTheSpec(string type, string size, int? length, string expected)
    {
        var e = FastenerCatalog.Evaluate(new FastenerRequest(type, size) { Length = length });

        var sheet = FastenerDrawing.Build(e);

        Assert.Contains(sheet.Texts, t => t.Text == expected);
        Assert.Contains(sheet.Paths, p => p.Style == LineStyle.Arrow);
    }

    [Theory]
    [InlineData("iso4017", "M10", 40)]
    [InlineData("iso4014", "M16", 90)]
    [InlineData("iso4762", "M6", 20)]
    [InlineData("iso10642", "M8", 25)]
    public void TheThreadRootLineStopsAtTheTipChamfer(string type, string size, int length)
    {
        var sheet = FastenerDrawing.Build(FastenerCatalog.Evaluate(new FastenerRequest(type, size) { Length = length }));
        (double X, double Y)[] Corners(DrawingPath path) => [.. Points.Matches(path.Data).Select(m =>
            (double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)))];

        // The shank outline: along the crest, down the chamfer, down the end face
        var outlines = sheet.Paths.Where(p => p.Style == LineStyle.Visible).Select(Corners)
            .Where(c => c.Length == 4 && c[2].X > c[1].X && Math.Abs(c[2].X - c[1].X - Math.Abs(c[2].Y - c[1].Y)) < 0.01)
            .ToList();
        var roots = sheet.Paths.Where(p => p.Style == LineStyle.Thin).Select(Corners)
            .Where(c => c.Length == 2 && c[0].Y == c[1].Y).ToList();

        Assert.Equal(2, outlines.Count);
        foreach (var outline in outlines)
        {
            var (start, end) = (outline[1], outline[2]);
            var root = Assert.Single(roots, c => c[1].X > outline[0].X && c[1].X <= end.X + 0.01 &&
                c[1].Y > Math.Min(start.Y, end.Y) && c[1].Y < Math.Max(start.Y, end.Y));
            Assert.Equal(Math.Abs(root[1].Y - start.Y), root[1].X - start.X, 0.01); // on the chamfer
        }
    }

    private const double DimensionText = 5;

    private static readonly Regex Numbers = new(@"-?\d+(\.\d+)?", RegexOptions.Compiled);

    /// <summary>The room a level dimension value takes: its width and the height of its capitals.</summary>
    private static (double Left, double Top, double Right, double Bottom) Box(DrawingText t)
    {
        var width = 0.56 * t.Size * t.Text.Length;
        var left = t.Anchor == "start" ? t.X : t.Anchor == "end" ? t.X - width : t.X - (width / 2);
        return (left + 0.3, t.Y - (0.72 * t.Size) + 0.2, left + width - 0.3, t.Y - 0.2);
    }

    /// <summary>Dimension values must not land on each other, on an outline or on a dimension line.</summary>
    private static IEnumerable<string> Clashes(DrawingSheet sheet)
    {
        var values = sheet.Texts.Where(t => t.Size == DimensionText).ToList();
        for (var i = 0; i < values.Count; i++)
        {
            var box = Box(values[i]);
            foreach (var other in values.Skip(i + 1))
            {
                var o = Box(other);
                if (box.Left < o.Right && o.Left < box.Right && box.Top < o.Bottom && o.Top < box.Bottom)
                {
                    yield return $"\"{values[i].Text}\" on \"{other.Text}\"";
                }
            }

            foreach (var path in sheet.Paths.Where(p => p.Style is LineStyle.Visible or LineStyle.Dimension))
            {
                if (path.Data.Contains('a', StringComparison.Ordinal))
                {
                    var n = Numbers.Matches(path.Data).Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray();
                    var (cx, cy, r) = (n[0] + n[2], n[1], n[2]); // a circle: its left point and radius
                    var near = Math.Sqrt(Math.Pow(Math.Clamp(cx, box.Left, box.Right) - cx, 2) + Math.Pow(Math.Clamp(cy, box.Top, box.Bottom) - cy, 2));
                    var far = Math.Sqrt(Math.Pow(Math.Max(cx - box.Left, box.Right - cx), 2) + Math.Pow(Math.Max(cy - box.Top, box.Bottom - cy), 2));
                    if (near < r && r < far)
                    {
                        yield return $"\"{values[i].Text}\" on a circle";
                    }

                    continue;
                }

                var points = Points.Matches(path.Data).Select(m => (X: double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                    Y: double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))).ToList();
                if (path.Data.EndsWith('z'))
                {
                    points.Add(points[0]);
                }

                for (var k = 0; k + 1 < points.Count; k++)
                {
                    if (Crosses(points[k], points[k + 1], box))
                    {
                        yield return $"\"{values[i].Text}\" on a {path.Style} line";
                        break;
                    }
                }
            }
        }
    }

    private static bool Crosses((double X, double Y) a, (double X, double Y) b, (double Left, double Top, double Right, double Bottom) box)
    {
        // Liang-Barsky: the part of the segment inside the box, if any
        double from = 0, to = 1;
        foreach (var (p, q) in new[]
        {
            (a.X - b.X, a.X - box.Left), (b.X - a.X, box.Right - a.X), (a.Y - b.Y, a.Y - box.Top), (b.Y - a.Y, box.Bottom - a.Y),
        })
        {
            if (p == 0)
            {
                if (q < 0)
                {
                    return false;
                }
            }
            else if (p < 0)
            {
                from = Math.Max(from, q / p);
            }
            else
            {
                to = Math.Min(to, q / p);
            }
        }

        return from < to;
    }

    [Fact]
    public void DimensionValuesAreLevelAndClearOfTheLines()
    {
        var sheets = new List<(string Name, DrawingSheet Sheet)>();
        foreach (var type in FastenerTypes.All)
        {
            foreach (var size in FastenerTypes.SizesFor(type))
            {
                var e = FastenerCatalog.Evaluate(new FastenerRequest(type.Id, size.Label));
                if (e.IsValid)
                {
                    sheets.Add((e.FileStem, FastenerDrawing.Build(e)));
                }
            }
        }

        foreach (var type in BearingData.Types)
        {
            foreach (var series in type.Series)
            {
                foreach (var size in series.Sizes)
                {
                    var e = BearingEvaluator.Evaluate(new("skf", type.Id, series.Key, size.BoreCode));
                    sheets.Add((e.FileStem, BearingDrawingSheet.Build(e)));
                    e = BearingEvaluator.Evaluate(new("skf", type.Id, series.Key, size.BoreCode, Internals: true, Seals: true));
                    sheets.Add((e.FileStem, BearingDrawingSheet.Build(e)));
                }
            }
        }

        foreach (var type in ProfileCatalogue.Types)
        {
            foreach (var size in type.Sizes)
            {
                var e = ProfileEvaluator.Evaluate(new ProfileRequest(type.Key, size.Label));
                sheets.Add((e.FileStem + " " + type.Key, ProfileDrawingSheet.Build(e)));
            }
        }

        foreach (var type in Misc.MiscData.Types)
        {
            foreach (var size in type.Sizes)
            {
                var e = Misc.MiscEvaluator.Evaluate(new Misc.MiscRequest(type.Id, size.Key));
                sheets.Add((e.FileStem, MiscDrawingSheet.Build(e)));
            }
        }

        sheets.AddRange(GearTests.Variants().Select(e => (e.FileStem, GearDrawingSheet.Build(e))));

        Assert.All(sheets, s => Assert.DoesNotContain(s.Sheet.Texts, t => t.Rotate != 0));
        var clashes = sheets.SelectMany(s => Clashes(s.Sheet).Select(c => $"{s.Name}: {c}")).ToList();
        Assert.True(clashes.Count == 0, $"{clashes.Count} clashes, e.g.\n" + string.Join('\n', clashes
            .GroupBy(c => c[..Math.Min(8, c.Length)] + c[c.IndexOf(':', StringComparison.Ordinal)..]).Take(40).Select(g => g.First())));
    }

    [Fact]
    public void TheScaleIsAStandardOneThatFits()
    {
        DrawingSheet Sheet(string size, double length) =>
            FastenerDrawing.Build(FastenerCatalog.Evaluate(new FastenerRequest("iso4017", size) { Length = length }));

        var small = Sheet("M3", 8);
        var big = Sheet("M24", 200);

        Assert.Equal("20:1", small.Scale);
        Assert.Equal("1:1", big.Scale);
        AssertOnSheet(big, "M24 x 200");
    }

    [Fact]
    public void BothRevisionBoxesSayRevisionZero()
    {
        var sheet = FastenerDrawing.Build(FastenerCatalog.Evaluate(new FastenerRequest("iso4017", "M10") { Length = 40 }));

        foreach (var heading in sheet.Texts.Where(t => t.Text == "REV No."))
        {
            Assert.Contains(sheet.Texts, t => t.Text == "0" && t.Y > heading.Y && t.Y - heading.Y < 10 && Math.Abs(t.X - heading.X) < 15);
        }

        Assert.Equal(2, sheet.Texts.Count(t => t.Text == "REV No."));
        Assert.DoesNotContain(sheet.Texts, t => t.Text.Contains("PDM", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASimplifiedBearingHasItsTables(bool detailed)
    {
        var sheet = BearingDrawingSheet.Build(
            BearingEvaluator.Evaluate(new("nsk", "deep-groove", "62", 4, "seals", Internals: detailed, Seals: detailed)));

        string[] expected = ["NSK 6204DDU", "Seals both sides", "DIMENSIONS", "Bore d", "RATINGS", "NOT NSK DIMENSIONS"];
        Assert.All(expected, words => Assert.Contains(sheet.Texts, t => t.Text == words));
        AssertOnSheet(sheet, "NSK 6204DDU");
    }

    [Fact]
    public void ASimplifiedBearingTakesItsCataloguesFigures()
    {
        // Made-up figures: none of a catalogue's are in the repo
        var item = new CatalogueItem(0, 0, 0, "6204-2Z", false, "1.1", 20, 47, 14, 99, 88, 1234, 0.5, "shields", false);
        var found = new CatalogueDetail(item, "Made-up bearings", 7, [new("Dynamic load rating", "C", "kN", "99")], []);

        var sheet = BearingDrawingSheet.Build(BearingEvaluator.Evaluate(new("skf", "deep-groove", "62", 4, "shields")), found);

        Assert.Contains(sheet.Texts, t => t.Text == "Dynamic load C, kN");
        Assert.Contains(sheet.Texts, t => t.Text == "99");
        Assert.Contains(sheet.Texts, t => t.Text == "500 g");
        Assert.DoesNotContain(sheet.Texts, t => t.Text.Contains("not held", StringComparison.Ordinal));
    }

    [Fact]
    public void ALengthIsNotAFactorAndNsksLettersAreTaken()
    {
        var item = new CatalogueItem(0, 0, 0, "6204", false, "13.1", 20, 47, 14, 99, 88, 1234, 0.5, "open", false);
        var found = new CatalogueDetail(item, "Made-up bearings", 7,
            [new("A", "A", "mm", "31"), new("Y3", "Y3", "", "2.7"), new("ds1 max", "ds1 max", "mm", "41")], [], "NSK");

        var texts = BearingDrawingSheet.Build(BearingEvaluator.Evaluate(new("nsk", "deep-groove", "62", 4)), found, held: true)
            .Texts.Select(t => t.Text).ToList();

        Assert.Contains("Factor Y3", texts);
        Assert.Contains("Abutment ds1 max", texts);
        Assert.DoesNotContain("Factor A", texts);
    }

    [Theory]
    [InlineData("skf", false, "Load ratings, speeds, mass: not held")]
    [InlineData("skf", true, "No catalogue line of exactly this name")]
    [InlineData("nsk", false, "Load ratings, speeds, mass: not held")]
    [InlineData("nsk", true, "No catalogue line of exactly this name")]
    public void BothSuppliersSayWhyThereAreNoRatings(string supplier, bool held, string words)
    {
        var sheet = BearingDrawingSheet.Build(BearingEvaluator.Evaluate(new(supplier, "deep-groove", "62", 4)), held: held);

        Assert.Contains(sheet.Texts, t => t.Text == words);
    }

    [Fact]
    public void EveryBearingHasADrawingOnTheSheet()
    {
        foreach (var type in BearingData.Types)
        {
            foreach (var series in type.Series)
            {
                foreach (var size in series.Sizes)
                {
                    var e = BearingEvaluator.Evaluate(new("skf", type.Id, series.Key, size.BoreCode));

                    var sheet = BearingDrawingSheet.Build(e);

                    AssertOnSheet(sheet, e.FileStem);
                    Assert.Contains(sheet.Paths, p => p.Style == LineStyle.Section);
                }
            }
        }
    }

    [Fact]
    public void EveryGearHasADrawingOnTheSheet()
    {
        foreach (var e in GearTests.Variants())
        {
            var sheet = GearDrawingSheet.Build(e);

            AssertOnSheet(sheet, e.FileStem);
            Assert.Contains(sheet.Texts, t => t.Text == "GEAR DATA");
            Assert.Contains(sheet.Texts, t => t.Text == e.FileStem);
        }
    }

    [Fact]
    public void EveryProfileHasADrawingOnTheSheet()
    {
        foreach (var type in ProfileCatalogue.Types)
        {
            foreach (var size in type.Sizes)
            {
                var e = ProfileEvaluator.Evaluate(new ProfileRequest(type.Key, size.Label));

                var sheet = ProfileDrawingSheet.Build(e);

                AssertOnSheet(sheet, e.FileStem + " " + type.Key);
            }
        }
    }
}
