using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Preview;

namespace FastenerStudio.Core.Tests;

public class WasherTests
{
    private static FastenerEvaluation Eval(string type, string size, string? grade = null, Dictionary<string, double>? dims = null) =>
        FastenerCatalog.Evaluate(new FastenerRequest(type, size, Grade: grade, Dimensions: dims));

    [Theory]
    [InlineData("iso7089", "M2", 14)]
    [InlineData("iso7090", "M5", 10)]
    [InlineData("iso7092", "M2", 14)]
    [InlineData("iso7093", "M3", 12)]
    [InlineData("iso7094", "M5", 10)]
    public void Washer_sizes_follow_the_tables(string type, string first, int count)
    {
        var sizes = FastenerTypes.SizesFor(FastenerTypes.Find(type)!);
        Assert.Equal(first, sizes[0].Label);
        Assert.Equal(count, sizes.Count);
    }

    [Fact]
    public void Large_washers_are_those_of_ISO_7093_1()
    {
        // ISO 7093-1:2000, tables 1 and 2: hole, outside, thickness. The macro had some of DIN 9021's.
        (double, double, double)[] table =
        [
            (3.2, 9, 0.8), (4.3, 12, 1), (5.3, 15, 1), (6.4, 18, 1.6), (8.4, 24, 2), (10.5, 30, 2.5),
            (13, 37, 3), (15, 44, 3), (17, 50, 3), (21, 60, 4), (25, 72, 5), (33, 92, 6),
        ];
        Assert.Equal(table, FastenerTypes.SizesFor(FastenerTypes.Find("iso7093")!).Select(s => Eval("iso7093", s.Label).Washer!)
            .Select(w => (w.InsideDiameter, w.OutsideDiameter, w.Thickness)));
    }

    [Fact]
    public void Washer_names_and_data_match_macro()
    {
        var e = Eval("iso7089", "M10");
        Assert.True(e.IsValid, string.Join(" ", e.Problems));
        Assert.Equal("FW_M10_200HV_N", e.FileStem);
        Assert.Equal("PLAIN WASHER M10 - 200 HV - ISO 7089", e.Description);
        Assert.False(e.Properties.ContainsKey("Pitch"));
        Assert.Equal((10.5, 20, 2), (e.Washer!.InsideDiameter, e.Washer.OutsideDiameter, e.Washer.Thickness));
        Assert.Equal("FW_M10_A4_L", Eval("iso7093", "M10", "A4").FileStem);
        Assert.Equal("AISI 304", Eval("iso7089", "M10", "A2").Washer!.Material);
        Assert.Equal("100 HV", Eval("iso7094", "M10", "A2").Washer!.Grade); // not offered: usual one
    }

    [Fact]
    public void Washers_have_no_thread_options()
    {
        var o = FastenerCatalog.Options("iso7089", "M10")!;
        Assert.Empty(o.Pitches);
        Assert.Empty(o.Lengths);
        var type = FastenerTypes.Find("iso7089")!;
        Assert.False(type.HasThread);
        Assert.Empty(type.OptionFlags);
    }

    [Fact]
    public void Washer_rules_are_checked()
    {
        Assert.Contains("Outside diameter must be larger than the inside.", Eval("iso7089", "M10", dims: new() { ["wd2"] = 10 }).Problems);
        Assert.False(Eval("iso7090", "M10", dims: new() { ["wh"] = 8 }).IsValid);
        Assert.True(Eval("iso7089", "M10", dims: new() { ["wh"] = 3 }).IsCustom);
    }

    [Fact]
    public void Plain_washer_volume_is_exact_and_preview_complete()
    {
        var recipe = FastenerCatalog.BuildRecipe(Eval("iso7089", "M10"));
        Assert.Equal(["Washer", "Fastener"], recipe.Operations.Select(o => o.Name));
        Assert.Equal(Math.PI * ((10 * 10) - (5.25 * 5.25)) * 2, recipe.Expected!.VolumeMm3!.Value, precision: 6);
        Assert.False(RecipeMesher.FromRecipe(recipe).Approximate);
    }

    [Fact]
    public void Chamfered_washer_loses_a_ring_half_the_thickness_deep()
    {
        var plain = FastenerCatalog.BuildRecipe(Eval("iso7089", "M10")).Expected!.VolumeMm3!.Value;
        var recipe = FastenerCatalog.BuildRecipe(Eval("iso7090", "M10"));
        Assert.Equal(["Washer", "Chamfer", "Fastener"], recipe.Operations.Select(o => o.Name));

        // Removed ring: triangle (width w, height 1) with its centroid w/3 inside the outer radius
        var w = 1 / Math.Tan(Math.PI / 6);
        var removed = 2 * Math.PI * (10 - (w / 3)) * (w * 1 / 2);
        Assert.Equal(plain - removed, recipe.Expected!.VolumeMm3!.Value, precision: 6);
    }
}
