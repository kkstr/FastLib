using FastenerStudio.Core.Bearings.Catalogue;
using FastenerStudio.Core.Drawing;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

/// <summary>The figures here are made up.</summary>
public class BearingInternalsTests
{
    private static CatalogueDetail Detail(
        string designation, string section, double bore, double outside, double width,
        params (string Symbol, string Value)[] figures) =>
        new(new CatalogueItem(0, 0, 0, designation, false, section, bore, outside, width, 10, 5, 8000, 0.1,
                CatalogueIndex.Closure(designation), false),
            "Test bearings", 3, [.. figures.Select(f => new CatalogueFigure(f.Symbol, f.Symbol, "mm", f.Value))], []);

    private static CatalogueModel Ball(string designation = "999", bool internals = true, bool seals = false) =>
        CatalogueShape.Build(Detail(designation, "1.1", 20, 50, 16, ("d1", "29"), ("D1", "40"), ("D2", "42"), ("r1,2 min", "1")),
            null, new(internals, seals))!;

    private static List<PatternedRevolve> Patterns(CatalogueModel model) => [.. model.Recipe.Operations.OfType<PatternedRevolve>()];

    [Fact]
    public void WithoutTheOptionsTheBearingIsAsBefore()
    {
        var model = Ball(internals: false);

        Assert.Empty(Patterns(model));
        Assert.Equal(2, model.Recipe.Expected!.Bodies);
        Assert.Contains(model.Notes, n => n.Contains("not modelled", StringComparison.Ordinal));
    }

    [Fact]
    public void BallsAndACageGoInFirstCageFirst()
    {
        var model = Ball();
        var operations = model.Recipe.Operations;

        Assert.Empty(model.Recipe.Validate());
        // The cage and its pockets come before there is anything else for a pocket to cut
        Assert.Equal("Cage", operations[0].Name);
        Assert.Equal("Cage Pockets", operations[1].Name);
        var balls = Patterns(model).Single(p => p.CutsFrom is null);
        Assert.Equal(2 + 1 + balls.Count, model.Recipe.Expected!.Bodies);
        // Balls are big enough to sit in both rings, and small enough to clear one another
        var ball = balls.Element.Outline(256).Max(p => p.R);
        Assert.InRange(ball, (40 - 29) / 4.0, 7.5);
        Assert.True(2 * balls.CentreR * Math.Sin(Math.PI / balls.Count) > 2 * ball);
        Assert.DoesNotContain(model.Notes, n => n.Contains("not modelled", StringComparison.Ordinal));
        // The rings got their raceways: less metal than plain rings
        var plain = Ball(internals: false).Recipe.Operations.OfType<RevolveProfile>().Sum(b => b.Volume());
        var rings = operations.OfType<RevolveProfile>().Where(b => b.Name.EndsWith("Ring", StringComparison.Ordinal)).Sum(b => b.Volume());
        Assert.True(rings < plain);
    }

    [Fact]
    public void ShapedSealsSitInAGroove()
    {
        var plain = Ball("999-2RS1", internals: false);
        var shaped = Ball("999-2RS1", internals: false, seals: true);
        RevolveProfile Named(CatalogueModel m, string name) => m.Recipe.Operations.OfType<RevolveProfile>().Single(b => b.Name == name);

        Assert.Empty(shaped.Recipe.Validate());
        Assert.Equal(4, Named(plain, "Seal Back").Points.Count);
        Assert.True(Named(shaped, "Seal Back").Points.Count > 4);
        Assert.True(Named(shaped, "Seal Back").Points.Max(p => p.R) > Named(plain, "Seal Back").Points.Max(p => p.R));
        Assert.True(Named(shaped, "Outer Ring").Volume() < Named(plain, "Outer Ring").Volume());
    }

    [Theory]
    // A pocket wholly inside its band removes the whole element
    [InlineData(0)]
    [InlineData(35)]
    [InlineData(90)]
    public void APocketInAThickBandRemovesTheWholeElement(double tilt)
    {
        var element = new RevolveProfile("Pocket", [new(-2, 0), new(2, 0), new(2, 1), new(-2, 1)], IsCut: true);
        var pockets = new PatternedRevolve("Pockets", element, 0, 20, tilt, 6, new CageBand(-10, 10, 10, 30));

        Assert.Equal(-6 * Math.PI * 4, pockets.Volume(), 2);
    }

    [Fact]
    public void APocketThroughAThinFlatBandRemovesASliceOfTheBall()
    {
        var half = Math.Sqrt(0.5);
        var sphere = new RevolveProfile("Pocket", [new(-1, 0), new(1, 0), new(0, 1)], IsCut: true,
            Arcs: [new(1, new(half, half)), new(2, new(-half, half))]);
        // Wide enough radially, 0.5 thick: the middle slice of a unit sphere
        var pockets = new PatternedRevolve("Pockets", sphere, 0, 20, 0, 2, new CageBand(-0.25, 0.25, 10, 30));

        var slice = Math.PI * (0.5 - (2 * Math.Pow(0.25, 3) / 3));
        Assert.Equal(-2 * slice, pockets.Volume(), 3);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    public void ElementBoundsReachTheOutsideOfTheCircle(double tilt)
    {
        var element = new RevolveProfile("Roller", [new(-2, 0), new(2, 0), new(2, 1), new(-2, 1)]);
        var rollers = new PatternedRevolve("Rollers", element, 0, 20, tilt, 4);
        var (sin, cos) = Math.SinCos(tilt * Math.PI / 180);

        var box = rollers.Bounds(PartAxis.Y);

        Assert.Equal(20 + (2 * sin) + cos, box.MaxX, 9);
        Assert.Equal(box.MaxX, box.MaxZ, 9);
        Assert.Equal((2 * cos) + sin, box.MaxY, 9);
    }

    [Fact]
    public void ARollerBearingGetsFlangesByItsDesign()
    {
        // As the catalogue prints them: a ring with no flange has no flange diameter d1
        CatalogueModel Roller(string designation, params (string, string)[] flange) => CatalogueShape.Build(
            Detail(designation, "6.1", 20, 50, 16, [("D1", "41"), ("F,E", "27"), .. flange]), null, new(Internals: true))!;
        // How far out the inner ring reaches near each face
        static (double, double) Ends(CatalogueModel m)
        {
            var points = m.Recipe.Operations.OfType<RevolveProfile>().Single(b => b.Name == "Inner Ring").Points;
            return (points.Where(p => p.Z < -7).Max(p => p.R), points.Where(p => p.Z > 7).Max(p => p.R));
        }

        var (nu, nj) = (Roller("NU 999"), Roller("NJ 999", ("d1", "30")));

        Assert.Empty(nj.Recipe.Validate());
        Assert.Contains(Patterns(nj), p => p.CutsFrom is null);
        // NJ has a flange on one side of its inner ring, the flange diameter 30; NU has none, its raceway 27
        Assert.Equal((13.5, 15.0), Ends(nj));
        Assert.Equal((13.5, 13.5), Ends(nu));
    }

    [Fact]
    public void TheDrawingCarriesTheCataloguesFigures()
    {
        var detail = Detail("999-2RS1", "1.1", 20, 50, 16, ("d1", "29"), ("D2", "42"), ("r1,2 min", "1"), ("da min", "25,6"));
        var model = CatalogueShape.Build(detail, null, new(Internals: true, Seals: true))!;

        var sheet = CatalogueDrawingSheet.Build(detail, model);
        var text = string.Join("\n", sheet.Texts.Select(t => t.Text));

        // Tables down the right: a heading with its unit, then a name and a value to a line
        Assert.All(["SKF 999-2RS1", "DIMENSIONS", "MOUNTING", "NOT SKF DIMENSIONS"], heading => Assert.Contains(sheet.Texts, t => t.Text == heading));
        Assert.Contains("da min", text, StringComparison.Ordinal);
        Assert.Contains("25.6", text, StringComparison.Ordinal);
        Assert.Contains("Seals both sides", text, StringComparison.Ordinal);
        Assert.Contains("Representative", text, StringComparison.Ordinal);
    }
}
