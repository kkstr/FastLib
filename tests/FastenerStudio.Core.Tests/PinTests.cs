using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

public class PinTests
{
    private static FastenerEvaluation Eval(string type, string size, double? length = null, string? grade = null,
        Dictionary<string, double>? dims = null) =>
        FastenerCatalog.Evaluate(new FastenerRequest(type, size, Length: length, Grade: grade, Dimensions: dims));

    [Fact]
    public void TheHardenedPinIsATickBoxOnThePlainOne()
    {
        var pair = Assert.Single(FastenerTypes.All, t => t.HardenedId is not null);
        var hardened = FastenerTypes.Find(pair.HardenedId!)!;

        Assert.Equal(("iso2338", "iso8734"), (pair.Id, hardened.Id));
        Assert.Equal(pair.Family, hardened.Family);
        Assert.Subset(
            FastenerTypes.SizesFor(pair).Select(s => s.Label).ToHashSet(),
            FastenerTypes.SizesFor(hardened).Select(s => s.Label).ToHashSet());
    }

    [Fact]
    public void Sizes_match_the_macro_and_hardened_pins_stop_at_20()
    {
        var plain = FastenerTypes.SizesFor(FastenerTypes.Find("iso2338")!);
        var hard = FastenerTypes.SizesFor(FastenerTypes.Find("iso8734")!);
        Assert.Equal(13, plain.Count);
        Assert.Equal(("2", "30"), (plain[0].Label, plain[^1].Label));
        Assert.Equal(11, hard.Count);
        Assert.Equal("20", hard[^1].Label);
        Assert.False(Eval("iso8734", "25").IsValid);
    }

    [Fact]
    public void Names_and_properties_match_macro()
    {
        var e = Eval("iso2338", "6", 24);
        Assert.True(e.IsValid, string.Join(" ", e.Problems));
        Assert.Equal("ISO2338_6x24_St", e.FileStem);
        Assert.Equal("DOWEL PIN 6 x 24 - St", e.Description);
        Assert.Equal("m6", e.Properties["Tolerance"]);
        Assert.Equal("24", e.Properties["Length"]);
        Assert.False(e.Properties.ContainsKey("Pitch"));
        Assert.False(e.Properties.ContainsKey("ThreadType"));
        Assert.Equal(1.2, e.Pin!.Chamfer);
        Assert.Equal("ISO8734_6x24_A-St", Eval("iso8734", "M6", 24).FileStem);
        Assert.Equal("Plain Carbon Steel", Eval("iso8734", "6", grade: "C1").Pin!.Material);
        Assert.Equal("AISI 304", Eval("iso2338", "6", grade: "A1").Pin!.Material);
    }

    [Fact]
    public void Lengths_run_from_2d_to_10d_with_4d_usual()
    {
        var options = FastenerCatalog.Options("iso2338", "6")!;
        Assert.Empty(options.Pitches);
        Assert.Equal((12, 60), (options.Lengths[0], options.Lengths[^1]));
        Assert.Equal(25, options.DefaultLength); // nearest standard length to 24
    }

    [Fact]
    public void Chamfer_rules_and_custom_flag_match_macro()
    {
        Assert.Contains("too big", Eval("iso2338", "6", 24, dims: new() { ["cPin"] = 3 }).Problems[0], StringComparison.Ordinal);
        Assert.Contains("too short", Eval("iso2338", "6", 3).Problems[0], StringComparison.Ordinal);
        var custom = Eval("iso2338", "6", 24, dims: new() { ["cPin"] = 1 });
        Assert.True(custom.IsCustom);
        Assert.Equal("ISO2338_6x24_St_CUSTOM", custom.FileStem);
    }

    [Fact]
    public void Recipe_is_a_chamfered_cylinder_with_a_cylinder_only_mate()
    {
        var recipe = FastenerCatalog.BuildRecipe(Eval("iso2338", "6", 24));
        Assert.Equal(["Body", "End Chamfer 1", "End Chamfer 2", "Fastener"], recipe.Operations.Select(o => o.Name));
        Assert.Equal("ISO2338_6x24_St", recipe.FileStem); // the new part is titled with this
        Assert.Null(Assert.IsType<MateReference>(recipe.Operations[^1]).SeatingFaceZ);

        // pi r^2 L less two 45 degree rings of leg c
        const double r = 3, c = 1.2, l = 24;
        var ring = Math.PI * ((r * r * c) - (((r * r * r) - Math.Pow(r - c, 3)) / 3));
        Assert.Equal((Math.PI * r * r * l) - (2 * ring), recipe.Expected!.VolumeMm3!.Value, 9);
        Assert.Equal(new Box3(-3, -3, -24, 3, 3, 0), recipe.Expected.BoundsMm);
    }
}
