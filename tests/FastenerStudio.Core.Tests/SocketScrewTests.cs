using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Preview;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

public class SocketScrewTests
{
    private static FastenerEvaluation Eval(string type, string size, double? length = null, ThreadMode thread = ThreadMode.None,
        bool finish = true, Dictionary<string, double>? dims = null, double? pitch = null) =>
        FastenerCatalog.Evaluate(new FastenerRequest(type, size, Pitch: pitch, Length: length, ThreadMode: thread,
            HeadChamfer: finish, Dimensions: dims));

    [Theory]
    [InlineData("iso4762", "M2", 14)]
    [InlineData("iso10642", "M2", 12)]
    [InlineData("iso7380-1", "M3", 8)]
    [InlineData("iso7380-2", "M3", 8)]
    public void Socket_screw_sizes_follow_the_tables(string type, string first, int count)
    {
        var sizes = FastenerTypes.SizesFor(FastenerTypes.Find(type)!);
        Assert.Equal(first, sizes[0].Label);
        Assert.Equal(count, sizes.Count);
    }

    [Fact]
    public void Cap_screw_names_data_and_thread_length_match_macro()
    {
        var e = Eval("iso4762", "M10", 50, ThreadMode.Modelled);
        Assert.True(e.IsValid, string.Join(" ", e.Problems));
        Assert.Equal("BT_M10x1.5x50_12.9_SH", e.FileStem);
        Assert.Equal("SOCKET HEAD CAP SCREW M10 x 50 - 12.9 - ISO 4762", e.Description);
        var s = e.Socket!;
        Assert.Equal((16, 10, 8, 5), (s.HeadDiameter, s.HeadHeight, s.SocketAcrossFlats, s.SocketDepth));
        Assert.Equal(32, s.ThreadLength); // 2d + 12
        Assert.Equal("32.0", e.Properties["ThreadLength"]);
        Assert.Equal("ISO 12474", Eval("iso4762", "M10", 50, pitch: 1.25).Standard);
        Assert.Equal(20, Eval("iso4762", "M10", 20).Socket!.ThreadLength); // short: threaded to the head
    }

    [Fact]
    public void Countersunk_length_is_overall()
    {
        var e = Eval("iso10642", "M10", 30);
        Assert.True(e.IsValid, string.Join(" ", e.Problems));
        var s = e.Socket!;
        Assert.Equal(6.2, s.HeadHeight, 6); // (22.4 - 10) / 2
        Assert.Equal(23.8, s.ShankLength, 6);
        var bounds = SocketScrewRecipe.Expected(s).BoundsMm;
        Assert.Equal(-23.8, bounds.MinZ, 6);
        Assert.Equal(6.2, bounds.MaxZ, 6);
        Assert.False(Eval("iso10642", "M10", 8).IsValid); // hardly longer than the head
        Assert.DoesNotContain(e.Dimensions, d => d.Key == DimensionKeys.SocketHeadHeight);
    }

    [Theory]
    [InlineData("iso4762", "M2", 25)]
    [InlineData("iso10642", "M10", 25)]
    [InlineData("iso7380-1", "M10", 25)]
    public void Lengths_and_default_follow_the_macro(string type, string size, double expectedDefault)
    {
        var t = FastenerTypes.Find(type)!;
        var s = FastenerTypes.SizesFor(t).First(x => x.Label == size);
        var options = FastenerCatalog.Options(type, size)!;
        Assert.All(options.Lengths, l => Assert.InRange(l, HexFasteners.MinLength(t, s), HexFasteners.MaxLength(t, s)));
        Assert.Equal(size == "M2" ? 8 : expectedDefault, options.DefaultLength);
    }

    [Fact]
    public void Every_standard_size_is_buildable_at_every_offered_length_end()
    {
        foreach (var type in FastenerTypes.All.Where(t => t.IsSocketScrew))
        {
            foreach (var size in FastenerTypes.SizesFor(type))
            {
                var options = FastenerCatalog.Options(type.Id, size.Label)!;
                foreach (var length in new[] { options.Lengths[0], options.DefaultLength, options.Lengths[^1] })
                {
                    var e = Eval(type.Id, size.Label, length, ThreadMode.Modelled);
                    Assert.True(e.IsValid, $"{type.Id} {size.Label} x {length}: {string.Join(" ", e.Problems)}");
                    var recipe = FastenerCatalog.BuildRecipe(e);
                    Assert.Empty(recipe.Validate());
                }
            }
        }
    }

    [Fact]
    public void Recipe_features_in_build_order()
    {
        var recipe = FastenerCatalog.BuildRecipe(Eval("iso4762", "M10", 30));
        Assert.Equal(["Shank", "Tip Chamfer", "Head", "Socket", "Socket Chamfer", "Head Round", "Fastener"],
            recipe.Operations.Select(o => o.Name));
        var socket = recipe.Operations.OfType<ExtrudeProfile>().Single();
        Assert.True(socket.IsCut);
        Assert.Equal((5, 10), (socket.ZStart, socket.ZEnd));
        var collar = FastenerCatalog.BuildRecipe(Eval("iso7380-2", "M10", 30));
        Assert.Equal(["Shank", "Tip Chamfer", "Collar", "Button Head", "Socket", "Fastener"], collar.Operations.Select(o => o.Name));
        Assert.DoesNotContain(FastenerCatalog.BuildRecipe(Eval("iso4762", "M10", 30, finish: false)).Operations,
            o => o.Name == "Head Round");
    }

    [Fact]
    public void Arc_profiles_measure_as_circles()
    {
        // quarter circle revolved = hemisphere
        var half = Math.Sqrt(0.5) * 5;
        var hemisphere = new RevolveProfile("Dome", [new(0, 0), new(0, 5), new(5, 0)], Arcs: [new ProfileArc(1, new(half, half))]);
        Assert.Empty(hemisphere.Validate());
        Assert.Equal(2 * Math.PI * 125 / 3, hemisphere.Volume(), 3);
        Assert.Equal(5, hemisphere.Bounds().MaxZ, 6);

        var flat = hemisphere with { Arcs = [new ProfileArc(1, new(2.5, 2.5))] };
        Assert.NotEmpty(flat.Validate());
    }

    [Fact]
    public void Expected_volumes_agree_with_the_profiles()
    {
        // Button head: the revolved dome profile must match the cylinder + spherical cap used for the check.
        var button = Eval("iso7380-1", "M10", 30);
        var recipe = FastenerCatalog.BuildRecipe(button);
        var head = (RevolveProfile)recipe.Operations.Single(o => o.Name == "Button Head");
        Assert.InRange(head.Volume(), 800, 1400);
        Assert.Equal(5.5, head.Bounds().MaxZ, 4);
        // The socket removes the crown, so the finished part is a little lower than k.
        Assert.InRange(recipe.Expected!.BoundsMm.MaxZ, 4.5, 5.49);

        // Head round: what the finish removes = socket chamfer + the ring between the arc and the square corner.
        var plain = FastenerCatalog.BuildRecipe(Eval("iso4762", "M10", 30, finish: false)).Expected!.VolumeMm3!.Value;
        var finished = FastenerCatalog.BuildRecipe(Eval("iso4762", "M10", 30)).Expected!.VolumeMm3!.Value;
        const double rf = 0.08 * 16;
        var half = Math.Sqrt(0.5);
        var ring = new RevolveProfile("Ring", [new(10, 8 - rf), new(10, 8), new(10 - rf, 8)],
            Arcs: [new ProfileArc(2, new(10 - rf + (rf * half), 8 - rf + (rf * half)))]);
        var chamfer = plain - finished - ring.Volume();
        Assert.Equal(ChamferByGrid(s: 8, rTop: 5.6), chamfer, 1);
    }

    /// <summary>Independent check: sum the 120 degree countersink depth over a fine grid outside the hex.</summary>
    private static double ChamferByGrid(double s, double rTop)
    {
        const int n = 1500;
        var cell = 2 * rTop / n;
        var sum = 0.0;
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                var x = -rTop + ((i + 0.5) * cell);
                var y = -rTop + ((j + 0.5) * cell);
                var r = Math.Sqrt((x * x) + (y * y));
                var inHex = Enumerable.Range(0, 3).All(k =>
                    Math.Abs((x * Math.Cos((k * Math.PI / 3) + (Math.PI / 6))) + (y * Math.Sin((k * Math.PI / 3) + (Math.PI / 6)))) <= s / 2);
                if (r < rTop && !inHex)
                {
                    sum += (rTop - r) / Math.Sqrt(3) * cell * cell;
                }
            }
        }

        return sum;
    }

    [Fact]
    public void Custom_dimensions_and_bad_values()
    {
        var custom = Eval("iso4762", "M10", 30, dims: new() { ["sSock"] = 7 });
        Assert.True(custom.IsCustom);
        Assert.EndsWith("_CUSTOM", custom.FileStem);
        Assert.False(Eval("iso4762", "M10", 30, dims: new() { ["sSock"] = 14 }).IsValid);
        Assert.False(Eval("iso4762", "M10", 30, dims: new() { ["tSock"] = 12 }).IsValid);
        Assert.False(Eval("iso7380-2", "M10", 30, dims: new() { ["dc"] = 15 }).IsValid);
    }

    [Fact]
    public void Preview_meshes_the_dome()
    {
        var mesh = RecipeMesher.FromRecipe(FastenerCatalog.BuildRecipe(Eval("iso7380-1", "M10", 30)));
        Assert.True(mesh.Approximate);
        Assert.Equal(5.5, mesh.Positions.Where((_, i) => i % 3 == 2).Max(), 3);
        Assert.All(mesh.Indices, i => Assert.InRange(i, 0, (mesh.Positions.Length / 3) - 1));
    }
}
