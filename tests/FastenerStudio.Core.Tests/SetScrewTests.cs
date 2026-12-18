using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

public class SetScrewTests
{
    private static FastenerEvaluation Eval(string type, string size, double? length = null, ThreadMode thread = ThreadMode.None,
        Dictionary<string, double>? dims = null) =>
        FastenerCatalog.Evaluate(new FastenerRequest(type, size, Length: length, ThreadMode: thread, Dimensions: dims));

    [Theory]
    [InlineData("iso4026")]
    [InlineData("iso4027")]
    [InlineData("iso4028")]
    [InlineData("iso4029")]
    public void Sizes_skip_M14_and_M30(string type)
    {
        var sizes = FastenerTypes.SizesFor(FastenerTypes.Find(type)!);
        Assert.Equal(12, sizes.Count);
        Assert.DoesNotContain(sizes, s => s.Label is "M14" or "M30");
    }

    [Fact]
    public void Names_data_and_point_lengths_match_macro()
    {
        var e = Eval("iso4026", "M6", 10, ThreadMode.Cosmetic);
        Assert.True(e.IsValid, string.Join(" ", e.Problems));
        Assert.Equal("BT_M6x1.0x10_45H_SSF", e.FileStem);
        Assert.Equal("SET SCREW FLAT POINT M6 x 10 - 45H - ISO 4026", e.Description);
        Assert.False(e.Properties.ContainsKey("ThreadLength"));
        Assert.Equal((3, 2, 4), (e.Set!.SocketAcrossFlats, e.Set.SocketDepth, e.Set.PointDiameter));
        Assert.Equal(1, e.Set.PointLength, 6);                                     // (6 - 4) / 2
        Assert.Equal(2.7, Eval("iso4027", "M6", 10).Set!.PointLength, 6);          // 0.45 d
        Assert.Equal(2.5, Eval("iso4028", "M6", 10).Set!.PointLength, 6);          // z + (d - dp) / 2
        Assert.Equal(1.5, Eval("iso4029", "M6", 10).Set!.PointLength, 6);          // (d - dz) / 2
        var stainless = FastenerCatalog.Evaluate(new FastenerRequest("iso4029", "M6", Length: 10, Grade: "A1-12H"));
        Assert.Equal("AISI 304", stainless.Set!.Material);
    }

    [Fact]
    public void Short_screws_are_refused_like_the_macro()
    {
        var e = Eval("iso4027", "M3", 3);
        Assert.False(e.IsValid);
        Assert.Contains("Too short", e.Problems[0], StringComparison.Ordinal);
        Assert.True(Eval("iso4027", "M3", 4).IsValid);
        Assert.False(Eval("iso4026", "M6", 10, dims: new() { ["dp"] = 6 }).IsValid);
        Assert.False(Eval("iso4029", "M6", 10, dims: new() { ["sSock"] = 5.5 }).IsValid);
        Assert.True(Eval("iso4029", "M6", 10, dims: new() { ["dz"] = 3.5 }).IsCustom);
    }

    [Theory]
    [InlineData("iso4026", new[] { "Body", "Socket", "Socket End Chamfer", "Flat Point", "Fastener" })]
    [InlineData("iso4027", new[] { "Body", "Socket", "Socket End Chamfer", "Cone Point", "Fastener" })]
    [InlineData("iso4028", new[] { "Body", "Socket", "Socket End Chamfer", "Dog Point", "Fastener" })]
    [InlineData("iso4029", new[] { "Body", "Socket", "Socket End Chamfer", "Cup Point Bevel", "Cup Point", "Fastener" })]
    public void Recipe_features_in_build_order(string type, string[] names)
    {
        var recipe = FastenerCatalog.BuildRecipe(Eval(type, "M10", 20));
        Assert.Equal(names, recipe.Operations.Select(o => o.Name));
        var socket = recipe.Operations.OfType<ExtrudeProfile>().Single();
        Assert.True(socket.IsCut);
        Assert.Equal((-20, -16), (socket.ZStart, socket.ZEnd)); // 4 deep from the socket end
        Assert.Equal(new Box3(-5, -5, -20, 5, 5, 0), recipe.Expected!.BoundsMm);
    }

    [Fact]
    public void Threads_cover_the_body()
    {
        var modelled = FastenerCatalog.BuildRecipe(Eval("iso4029", "M10", 20, ThreadMode.Modelled));
        var thread = modelled.Operations.OfType<ThreadFeature>().Single();
        Assert.Equal((-20, 0, 1.5), (thread.StartZ, thread.EndZ, thread.OverrunMm));
        Assert.Null(modelled.Expected!.VolumeMm3);
        var cosmetic = FastenerCatalog.BuildRecipe(Eval("iso4029", "M10", 20, ThreadMode.Cosmetic)).Operations.OfType<ThreadFeature>().Single();
        Assert.Equal(-2, cosmetic.EndZ, 6); // stops where the point bevel starts
        Assert.Equal(-20 + HexFasteners.AutoTipChamfer(10, 1.5), cosmetic.StartZ, 6);
    }

    [Fact]
    public void Expected_volume_agrees_with_the_cut_profiles()
    {
        // Dog point: cylinder minus socket, chamfer ring and the revolved dog cut clipped to the body.
        var spec = Eval("iso4028", "M10", 20).Set!;
        const double r = 5;
        var rp = spec.PointDiameter / 2;
        var removed = new RevolveProfile("Removed", [new(0, rp), new(-spec.DogLength, rp), new(-(spec.DogLength + r - rp), r), new(0, r)]);
        var c = spec.EndChamfer;
        var chamfer = new RevolveProfile("Chamfer", [new(0, r - c), new(0, r), new(-c, r)]);
        var socket = Math.Sqrt(3) / 2 * spec.SocketAcrossFlats * spec.SocketAcrossFlats * spec.SocketDepth;
        var expected = (Math.PI * r * r * 20) - removed.Volume() - chamfer.Volume() - socket;
        Assert.Equal(expected, SetScrewRecipe.Expected(spec).VolumeMm3!.Value, 6);
    }

    [Fact]
    public void Every_offered_length_that_fits_builds_a_valid_recipe()
    {
        foreach (var type in FastenerTypes.All.Where(t => t.IsSetScrew))
        {
            foreach (var size in FastenerTypes.SizesFor(type))
            {
                var options = FastenerCatalog.Options(type.Id, size.Label)!;
                Assert.True(Eval(type.Id, size.Label, thread: ThreadMode.Modelled).IsValid, $"{type.Id} {size.Label} default");
                foreach (var length in options.Lengths)
                {
                    var e = Eval(type.Id, size.Label, length, ThreadMode.Cosmetic);
                    if (e.IsValid)
                    {
                        Assert.Empty(FastenerCatalog.BuildRecipe(e).Validate());
                    }
                }
            }
        }
    }
}
