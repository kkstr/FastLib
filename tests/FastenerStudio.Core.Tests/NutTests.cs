using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Preview;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

public class NutTests
{
    private static FastenerEvaluation Eval(string type, string size, double? pitch = null, string? grade = null,
        ThreadMode thread = ThreadMode.Modelled, bool chamfer = true, bool countersink = true, bool washerFace = false,
        Dictionary<string, double>? dims = null) =>
        FastenerCatalog.Evaluate(new FastenerRequest(type, size, pitch, null, grade, null, thread, false, true, true, dims,
            chamfer, countersink, washerFace));

    [Fact]
    public void Nut_sizes_follow_the_tables()
    {
        string[] all = ["M2", "M2.5", "M3", "M4", "M5", "M6", "M8", "M10", "M12", "M14", "M16", "M20", "M24", "M30"];
        Assert.Equal(all, FastenerTypes.SizesFor(FastenerTypes.Find("iso4032")!).Select(s => s.Label));
        Assert.Equal(all[4..], FastenerTypes.SizesFor(FastenerTypes.Find("iso4033")!).Select(s => s.Label));
        Assert.Equal(all[4..], FastenerTypes.SizesFor(FastenerTypes.Find("iso4034")!).Select(s => s.Label));
        Assert.Equal(all[4..12], FastenerTypes.SizesFor(FastenerTypes.Find("iso4161")!).Select(s => s.Label));
    }

    [Fact]
    public void Hex_nut_names_match_macro()
    {
        var e = Eval("iso4032", "M10");
        Assert.True(e.IsValid, string.Join(" ", e.Problems));
        Assert.Equal("NT_M10x1.5_8_H", e.FileStem);
        Assert.Equal("HEX NUT M10 - 8 - ISO 4032", e.Description);
        Assert.False(e.Properties.ContainsKey("Length"));
        var spec = Assert.IsType<NutSpec>(e.Spec);
        Assert.Equal(8.4, spec.Height);
        Assert.Equal(16, spec.AcrossFlats);
    }

    [Fact]
    public void Fine_thin_nut_uses_fine_standard()
    {
        var e = Eval("iso4035", "M12", pitch: 1.25, grade: "05");
        Assert.Equal("NT_M12x1.25_05_TH", e.FileStem);
        Assert.Equal("HEX THIN NUT M12x1.25 - 05 - ISO 8675", e.Description);
        Assert.False(e.IsCustom);
    }

    [Fact]
    public void Options_have_pitches_but_no_lengths()
    {
        var o = FastenerCatalog.Options("iso4032", "M10")!;
        Assert.Empty(o.Lengths);
        Assert.Contains(o.Pitches, p => p.Kind == PitchKind.Fine);
    }

    [Fact]
    public void Countersink_depth_matches_macro_formula()
    {
        var spec = (NutSpec)Eval("iso4032", "M10").Spec!;
        var d1 = 10 - (1.082532 * 1.5);
        Assert.Equal(((1.05 * 10) - d1) / 2 / Math.Tan(Math.PI / 3), HexNuts.CountersinkDepth(spec), precision: 9);
    }

    [Fact]
    public void Nut_rules_are_checked()
    {
        Assert.Contains("Nut across flats is too small for the thread.", Eval("iso4032", "M10", dims: new() { ["s"] = 11 }).Problems);
        Assert.Contains("Nut height is too small for the pitch.", Eval("iso4032", "M10", dims: new() { ["m"] = 2.5 }).Problems);
        Assert.Contains("Washer face diameter must be between 1.1 d and s.", Eval("iso4032", "M10", washerFace: true, dims: new() { ["dw"] = 10.5 }).Problems);
        Assert.Contains("Flange thickness must be less than half the nut height.", Eval("iso4161", "M10", dims: new() { ["c"] = 6 }).Problems);
    }

    [Fact]
    public void Washer_face_only_where_offered()
    {
        Assert.False(((NutSpec)Eval("iso4035", "M10", washerFace: true).Spec!).WasherFaceOn);
        Assert.True(((NutSpec)Eval("iso4032", "M10", washerFace: true).Spec!).WasherFaceOn);
    }

    [Fact]
    public void Modelled_recipe_overhangs_threads_and_trims()
    {
        var recipe = FastenerCatalog.BuildRecipe(Eval("iso4032", "M10"));
        Assert.Empty(recipe.Validate());
        Assert.Equal(["Nut", "Nut Overhang", "Thread", "Trim Top", "Trim Bearing Side", "Nut Chamfer 1", "Nut Chamfer 2",
            "Countersink 2", "Countersink 1", "Fastener"], recipe.Operations.Select(o => o.Name));
        var thread = Assert.IsType<ThreadFeature>(recipe.Operations[2]);
        Assert.False(thread.External);
        Assert.Equal(-1.5, thread.StartZ);
        Assert.Equal(8.4 + 1.5, thread.EndZ);
    }

    [Fact]
    public void Flange_nut_and_washer_face_skip_the_bearing_chamfer()
    {
        var flange = FastenerCatalog.BuildRecipe(Eval("iso4161", "M10", thread: ThreadMode.Cosmetic)).Operations.Select(o => o.Name).ToList();
        Assert.Equal(["Nut", "Flange", "Nut Chamfer 1", "Countersink 2", "Countersink 1", "Cosmetic Thread", "Fastener"], flange);
        var wf = FastenerCatalog.BuildRecipe(Eval("iso4032", "M10", washerFace: true, thread: ThreadMode.None)).Operations.Select(o => o.Name).ToList();
        Assert.Equal(["Nut", "Nut Chamfer 1", "Washer Face", "Countersink 2", "Countersink 1", "Fastener"], wf);
    }

    [Fact]
    public void Plain_nut_volume_is_exact()
    {
        var spec = (NutSpec)Eval("iso4032", "M10", thread: ThreadMode.None, chamfer: false, countersink: false).Spec!;
        var d1 = 10 - (1.082532 * 1.5);
        var expected = ((Math.Sqrt(3) / 2 * 16 * 16) - (Math.PI * d1 * d1 / 4)) * 8.4;
        Assert.Equal(expected, NutRecipe.Expected(spec).VolumeMm3!.Value, precision: 6);
        Assert.Equal(new Box3(-16 / Math.Sqrt(3), -8, 0, 16 / Math.Sqrt(3), 8, 8.4), NutRecipe.Expected(spec).BoundsMm);
    }

    [Fact]
    public void Nut_preview_has_a_hole()
    {
        var mesh = RecipeMesher.FromRecipe(FastenerCatalog.BuildRecipe(Eval("iso4032", "M10", thread: ThreadMode.None)));
        var r = Enumerable.Range(0, mesh.Positions.Length / 3)
            .Select(i => Math.Sqrt((mesh.Positions[3 * i] * mesh.Positions[3 * i]) + (mesh.Positions[(3 * i) + 1] * mesh.Positions[(3 * i) + 1])))
            .Min();
        Assert.Equal((10 - (1.082532 * 1.5)) / 2, r, precision: 4);
    }
}
