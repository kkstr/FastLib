using System.Globalization;
using System.Text.RegularExpressions;
using FastenerStudio.Core.Bearings;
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
