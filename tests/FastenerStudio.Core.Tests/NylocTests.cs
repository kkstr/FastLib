using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

public class NylocTests
{
    private static FastenerEvaluation Eval(string size, ThreadMode thread = ThreadMode.None, bool chamfer = true,
        double? pitch = null, Dictionary<string, double>? dims = null) =>
        FastenerCatalog.Evaluate(new FastenerRequest("iso7040", size, Pitch: pitch, ThreadMode: thread,
            NutChamfer: chamfer, NutCountersink: chamfer, Dimensions: dims));

    [Fact]
    public void Sizes_names_and_data_match_macro()
    {
        var sizes = FastenerTypes.SizesFor(FastenerTypes.Find("iso7040")!);
        Assert.Equal("M3", sizes[0].Label);
        Assert.Equal(12, sizes.Count);

        var e = Eval("M10");
        Assert.True(e.IsValid, string.Join(" ", e.Problems));
        Assert.Equal("NT_M10x1.5_8_NY", e.FileStem);
        Assert.Equal("NYLON INSERT LOCK NUT M10 - 8 - ISO 7040", e.Description);
        Assert.Equal((16, 8.4, 11.9), (e.Nut!.AcrossFlats, e.Nut.Height, e.Nut.OverallHeight));
        Assert.Equal("ISO 10512", Eval("M10", pitch: 1.25).Standard);
        Assert.Contains(e.Dimensions, d => d.Key == DimensionKeys.OverallHeight);
    }

    [Fact]
    public void Overall_heights_are_the_maximum_of_ISO_7040_2012()
    {
        // Table 1, h max. The macro's were DIN 982's from M10 up.
        double[] table = [4.5, 6, 6.8, 8, 9.5, 11.9, 14.9, 17, 19.1, 22.8, 27.1, 32.6];
        Assert.Equal(table, FastenerTypes.SizesFor(FastenerTypes.Find("iso7040")!).Select(s => Eval(s.Label).Nut!.OverallHeight));
    }

    [Fact]
    public void Recipe_has_a_collar_one_countersink_and_a_nylon_body()
    {
        var recipe = FastenerCatalog.BuildRecipe(Eval("M10"));
        Assert.Equal(["Nut", "Collar", "Nut Chamfer 1", "Nut Chamfer 2", "Countersink 1", "Collar Outer Round",
            "Collar Inner Round", "Nylon Insert", "Fastener"], recipe.Operations.Select(o => o.Name));
        var insert = (RevolveProfile)recipe.Operations.Single(o => o.Name == "Nylon Insert");
        Assert.Equal("Nylon 6/10", insert.Body!.Material);
        Assert.Equal(2, recipe.Expected!.Bodies);
        Assert.Equal(11.9, recipe.Expected.BoundsMm.MaxZ);
        Assert.Empty(recipe.Validate());
        // plain nuts are still one body
        Assert.Equal(1, FastenerCatalog.BuildRecipe(FastenerCatalog.Evaluate(new FastenerRequest("iso4032", "M10"))).Expected!.Bodies);
    }

    [Fact]
    public void Expected_volume_agrees_with_the_profiles()
    {
        var spec = Eval("M10", chamfer: false).Nut!;
        var recipe = NutRecipe.Build(Eval("M10", chamfer: false));
        RevolveProfile Op(string name) => (RevolveProfile)recipe.Operations.Single(o => o.Name == name);

        var top = spec.OverallHeight;
        var height = top - spec.Height;
        var (rOut, rCb) = (spec.CollarRadius, spec.CounterboreRadius);
        var rBore = spec.BoreDiameter / 2;
        var hex = Math.Sqrt(3) / 2 * 16 * 16;
        var collar = Math.PI * ((rOut * rOut) - (rCb * rCb)) * height;

        // What each round removes = its cut profile clipped to the collar: square corner less quarter circle.
        var rf = Math.Min(0.3 * height, 0.4 * (rOut - rCb));
        double Round(double edge, int side)
        {
            var rc = edge - (side * rf);
            var half = Math.Sqrt(0.5);
            return new RevolveProfile("x", [new(top - rf, edge), new(top, edge), new(top, rc)],
                Arcs: [new ProfileArc(2, new(top - rf + (rf * half), rc + (side * rf * half)))]).Volume();
        }

        var expected = ((hex - (Math.PI * rBore * rBore)) * spec.Height) + collar - Round(rOut, 1) - Round(rCb, -1)
            + Op("Nylon Insert").Volume();
        Assert.Equal(expected, recipe.Expected!.VolumeMm3!.Value, 3);
    }

    [Theory]
    [InlineData("hN", 8.6)]
    [InlineData("s", 11.5)]
    [InlineData("hexf", 0.86)]
    public void Bad_dimensions_are_refused(string key, double value) =>
        Assert.False(Eval("M10", dims: new() { [key] = value }).IsValid);

    [Fact]
    public void Every_size_builds_a_valid_recipe()
    {
        foreach (var size in FastenerTypes.SizesFor(FastenerTypes.Find("iso7040")!))
        {
            var e = Eval(size.Label, ThreadMode.Modelled);
            Assert.True(e.IsValid, $"{size.Label}: {string.Join(" ", e.Problems)}");
            Assert.Empty(FastenerCatalog.BuildRecipe(e).Validate());
        }
    }
}
