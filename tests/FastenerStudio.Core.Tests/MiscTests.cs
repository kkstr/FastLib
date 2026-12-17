using FastenerStudio.Core.Drawing;
using FastenerStudio.Core.Misc;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

public class MiscTests
{
    private static IEnumerable<MiscEvaluation> Every() =>
        from type in MiscData.Types
        from size in type.Sizes
        select MiscEvaluator.Evaluate(new MiscRequest(type.Id, size.Key));

    [Fact]
    public void TheTablesHaveEverySize()
    {
        Assert.Equal(87,MiscData.Find("din471")!.Sizes.Count);   // 3 to 300
        Assert.Equal(88, MiscData.Find("din472")!.Sizes.Count);   // 8 to 300
        Assert.Equal(83, MiscData.Find("iso3601")!.Sizes.Count);  // 001-050, 102-134
        Assert.Equal(116, MiscData.Find("iso6194")!.Sizes.Count);
        Assert.All(MiscData.Types, t => Assert.Equal(t.Sizes.Count, t.Sizes.Select(s => s.Key).Distinct().Count()));
    }

    [Fact]
    public void CirclipGroovesSitBetweenTheRingAndTheNominalDiameter()
    {
        foreach (var size in MiscData.Find("din471")!.Sizes)
        {
            Assert.True(size["d3"] < size["d2"] && size["d2"] < size["d1"], $"DIN 471 {size.Key}");
            Assert.True(size["m"] > size["s"] && size["a"] > size["b"], $"DIN 471 {size.Key}");
        }

        foreach (var size in MiscData.Find("din472")!.Sizes)
        {
            Assert.True(size["d1"] < size["d2"] && size["d2"] < size["d3"], $"DIN 472 {size.Key}");
            Assert.True(size["m"] > size["s"] && size["a"] > size["b"], $"DIN 472 {size.Key}");
        }

        foreach (var type in new[] { "din471", "din472" })
        {
            var d1 = MiscData.Find(type)!.Sizes.Select(s => s["d1"]).ToList();
            Assert.Equal(d1.Order(), d1);
        }
    }

    [Fact]
    public void ORingVolumesMatchTheStandard()
    {
        foreach (var size in MiscData.Find("iso3601")!.Sizes)
        {
            var e = MiscEvaluator.Evaluate(new MiscRequest("iso3601", size.Key));
            var volume = MiscRecipe.Build(e).Expected!.VolumeMm3!.Value / 1000;
            Assert.True(Math.Abs(volume - size["volume"]) <= Math.Max(0.001, 0.02 * size["volume"]),
                $"{size.Key}: {volume:0.0000} cm³, the standard says {size["volume"]}");
        }
    }

    [Fact]
    public void EveryStandardPartIsValidCleanAndBuildable()
    {
        foreach (var e in Every())
        {
            Assert.True(e.IsValid, e.FileStem + ": " + string.Join(" ", e.Problems));
            Assert.Empty(e.Deviations);
            var recipe = MiscRecipe.Build(e);
            Assert.Empty(recipe.Validate());
            var measured = RecipeVolume.Measure(recipe).Sum(b => b.VolumeMm3);
            Assert.Equal(recipe.Expected!.VolumeMm3!.Value, measured, recipe.Expected.VolumeMm3.Value * 1e-3);
        }
    }

    [Fact]
    public void TheSimplifiedCirclipWeighsAboutWhatTheStandardSays()
    {
        // Mostly within 30 %; the lugs make the smallest rings up to twice as heavy
        foreach (var e in Every().Where(e => e.Type!.Kind is MiscKind.ShaftCirclip or MiscKind.BoreCirclip))
        {
            var grams = MiscRecipe.CirclipShape(e).Volume() * 1e-9 * 7800 * 1000;
            var ratio = grams / e.Size!["mass"];
            Assert.True(ratio is > 0.8 and < 2.5 && (ratio < 1.5 || e.Size["d1"] < 11), $"{e.FileStem}: {grams:0.###} g, DIN {e.Size["mass"]} g");
        }
    }

    [Fact]
    public void TheCirclipHoleSitsInsideItsLug()
    {
        foreach (var e in Every().Where(e => e.Type!.Kind is MiscKind.ShaftCirclip or MiscKind.BoreCirclip))
        {
            var shape = MiscRecipe.CirclipShape(e);
            var area = shape.Area();
            var outline = Math.Abs(SketchGeometry.SignedArea(shape.Loops[0]));
            Assert.Equal(outline - (2 * Math.PI * Math.Pow(e["d5"] / 2, 2)), area, 1e-9);
            var lugMargin = (e["a"] - e["d5"]) / 2;
            Assert.True(lugMargin > 0.2, e.FileStem);
            var box = shape.Bounds();
            var shaft = e.Type!.Kind == MiscKind.ShaftCirclip;
            // Widest at the top, opposite the opening
            Assert.Equal(shaft ? (e["d3"] / 2) + e["b"] : e["d3"] / 2, box.MaxY, 1e-9);
        }
    }

    [Fact]
    public void EveryCirclipOutlineIsSimpleAndLeavesMetalRoundItsHoles()
    {
        static double Cross(PlanePoint o, PlanePoint p, PlanePoint q) => ((p.X - o.X) * (q.Y - o.Y)) - ((p.Y - o.Y) * (q.X - o.X));

        foreach (var e in Every().Where(e => e.Type!.Kind is MiscKind.ShaftCirclip or MiscKind.BoreCirclip))
        {
            var shape = MiscRecipe.CirclipShape(e);
            var points = SketchGeometry.Outline(shape.Loops[0], 12);
            var n = points.Count;
            for (var i = 0; i < n; i++)
            {
                var (a, b) = (points[i], points[(i + 1) % n]);
                for (var j = i + 2; j < n && !(i == 0 && j == n - 1); j++)
                {
                    var (c, d) = (points[j], points[(j + 1) % n]);
                    Assert.False(Cross(a, b, c) * Cross(a, b, d) < 0 && Cross(c, d, a) * Cross(c, d, b) < 0, $"{e.FileStem} crosses itself");
                }
            }

            var fine = SketchGeometry.Outline(shape.Loops[0]);
            foreach (var hole in shape.Loops.Skip(1).Select(l => (SketchCircleCurve)l.Curves[0]))
            {
                var nearest = Enumerable.Range(0, fine.Count).Min(i => Distance(hole.Centre, fine[i], fine[(i + 1) % fine.Count]));
                Assert.True(nearest - hole.Radius > 0.1 * hole.Radius, $"{e.FileStem}: {nearest - hole.Radius:0.###} mm round a hole");
            }
        }

        static double Distance(PlanePoint p, PlanePoint a, PlanePoint b)
        {
            var (dx, dy) = (b.X - a.X, b.Y - a.Y);
            var length = (dx * dx) + (dy * dy);
            var t = length > 0 ? Math.Clamp((((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / length, 0, 1) : 0;
            return Math.Sqrt(Math.Pow(a.X + (t * dx) - p.X, 2) + Math.Pow(a.Y + (t * dy) - p.Y, 2));
        }
    }

    [Fact]
    public void OddCustomCirclipsAreRefusedOrStillClose()
    {
        foreach (var type in new[] { "din471", "din472" })
        {
            foreach (var key in new[] { "8", "40", "300" })
            {
                foreach (var dimension in new[] { "d3", "a", "b", "d5" })
                {
                    foreach (var factor in new[] { 0.05, 0.4, 0.8, 1.25, 2, 6 })
                    {
                        var value = MiscData.Find(type)!.Find(key)![dimension] * factor;
                        var e = MiscEvaluator.Evaluate(new MiscRequest(type, key, new Dictionary<string, double> { [dimension] = value }));
                        if (e.IsValid)
                        {
                            var recipe = MiscRecipe.Build(e);
                            Assert.Empty(recipe.Validate());
                            Assert.True(double.IsFinite(recipe.Expected!.VolumeMm3!.Value));
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void SketchAreasAndBoundsAreExact()
    {
        // A 10 x 10 square with a half circle of radius 5 on top, and a hole of radius 1
        var loop = new SketchLoop(
        [
            new SketchLineCurve(new(0, 0), new(10, 0)),
            new SketchLineCurve(new(10, 0), new(10, 10)),
            new SketchArcCurve(new(10, 10), new(0, 10), new(5, 15)),
            new SketchLineCurve(new(0, 10), new(0, 0)),
        ]);
        var shape = new ExtrudeSketch("Test", [loop, new SketchLoop([new SketchCircleCurve(new(5, 5), 1)])], 2);

        Assert.Empty(shape.Validate());
        Assert.Equal(100 + (Math.PI * 25 / 2) - Math.PI, shape.Area(), 1e-9);
        Assert.Equal(new Box3(0, 0, 0, 10, 15, 2), shape.Bounds());
    }

    [Theory]
    [InlineData("din471", "12", "DIN471_12x1", "CIRCLIP FOR SHAFT 12x1")]
    [InlineData("din472", "47", "DIN472_47x1.75", "CIRCLIP FOR BORE 47x1.75")]
    [InlineData("iso3601", "011", "ISO3601-1_011A-7.65x1.78_NBR", "O-RING 7.65x1.78 NBR")]
    [InlineData("iso6194", "30x47x7", "ISO6194-1_30x47x7_NBR_SIMPLE", "SHAFT SEAL 30x47x7 NBR (SIMPLIFIED)")]
    public void NamesFollowTheStandard(string type, string size, string stem, string description)
    {
        var e = MiscEvaluator.Evaluate(new MiscRequest(type, size));

        Assert.Equal(stem, e.FileStem);
        Assert.Equal(description, e.Description);
    }

    [Fact]
    public void ChangesAreDeviationsAndImpossibleShapesAreProblems()
    {
        var thicker = MiscEvaluator.Evaluate(new MiscRequest("din471", "20", new Dictionary<string, double> { ["s"] = 1.5 }));
        var stainless = MiscEvaluator.Evaluate(new MiscRequest("din471", "20", Material: "stainless"));
        var bigHole = MiscEvaluator.Evaluate(new MiscRequest("din471", "20", new Dictionary<string, double> { ["d5"] = 4 }));
        var thinSeal = MiscEvaluator.Evaluate(new MiscRequest("iso6194", "30x47x7", new Dictionary<string, double> { ["D"] = 33 }));

        Assert.True(thicker.IsValid && thicker.IsCustom);
        Assert.Contains(thicker.Deviations, d => d.Contains("Thickness", StringComparison.Ordinal));
        Assert.EndsWith("_CUSTOM", thicker.FileStem, StringComparison.Ordinal);
        Assert.Contains(stainless.Deviations, d => d.Contains("Stainless", StringComparison.Ordinal));
        Assert.Equal("DIN471_20x1.2_STAINLESS", stainless.FileStem);
        Assert.False(bigHole.IsValid);
        Assert.False(thinSeal.IsValid);
        Assert.False(MiscEvaluator.Evaluate(new MiscRequest("din471", "999")).IsValid);
    }

    [Fact]
    public void EveryPartHasADrawingWithItsWeight()
    {
        foreach (var e in Every())
        {
            var sheet = MiscDrawingSheet.Build(e);
            Assert.Contains(sheet.Texts, t => t.Text == e.FileStem);
            Assert.DoesNotContain(sheet.Texts, t => t.Text.Contains("N/A g", StringComparison.Ordinal));
        }

        var circlip = MiscDrawingSheet.Build(MiscEvaluator.Evaluate(new MiscRequest("din471", "12")));
        Assert.Contains(circlip.Texts, t => t.Text == "0.5 g"); // the standard's mass
        Assert.Contains(circlip.Texts, t => t.Text == "HARDENED AND TEMPERED");
    }

    [Fact]
    public void ABatchTakesARangeOfSizes()
    {
        var items = MiscBatchPlanner.Plan(new MiscBatchRequest("din471", "10", "20"));

        Assert.Equal(11, items.Count);
        Assert.Equal("DIN471_10x1.SLDPRT", items[0].FileName);
        Assert.All(items, i => Assert.True(i.IsValid));
        Assert.Equal(116, MiscBatchPlanner.Plan(new MiscBatchRequest("iso6194")).Count);
    }

    [Fact]
    public void AMaterialMayBeOneOfThePartsOwnOrAnyNameFromTheCadLibrary()
    {
        var own = MiscEvaluator.Evaluate(new MiscRequest("din471", "20", Material: "stainless"));
        var sameByName = MiscEvaluator.Evaluate(new MiscRequest("din471", "20", Material: own.Material));
        Assert.Equal(own.FileStem, sameByName.FileStem);

        var other = MiscEvaluator.Evaluate(new MiscRequest("din471", "20", Material: " AISI 1045 Steel, cold drawn "));
        Assert.True(other.IsValid);
        Assert.Equal("AISI 1045 Steel, cold drawn", other.Material);
        Assert.Contains("AISI-1045-STEEL-COLD-DRAWN", other.FileStem, StringComparison.Ordinal);
    }
}
