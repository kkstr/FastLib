using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

/// <summary>Values checked against FastenerGenerator.bas behaviour.</summary>
public class HexFastenerTests
{
    private static FastenerEvaluation Eval(string type, string size, double? length = null, double? pitch = null,
        string? grade = null, bool lh = false, Dictionary<string, double>? dims = null,
        ThreadMode thread = ThreadMode.Modelled, bool tip = true, bool head = true) =>
        HexFasteners.Evaluate(new FastenerRequest(type, size, pitch, length, grade, null, thread, lh, tip, head, dims));

    [Theory]
    [InlineData(3, 0.5, 0.55)]     // macro comment: M3 0.55
    [InlineData(6, 1, 1.05)]       // M6 1.05
    [InlineData(8, 1.25, 1.35)]    // M8 1.35
    [InlineData(12, 1.75, 1.95)]   // M12 1.95
    [InlineData(16, 2, 2.35)]      // M16 2.35
    [InlineData(24, 3, 3.5)]       // M24 3.5
    public void Tip_chamfer_matches_macro_table(double d, double p, double expected) =>
        Assert.Equal(expected, HexFasteners.AutoTipChamfer(d, p), precision: 9);

    [Theory]
    [InlineData(10, 100, 26)]
    [InlineData(10, 125, 26)]
    [InlineData(10, 150, 32)]
    [InlineData(10, 220, 45)]
    public void Bolt_thread_length_b(double d, double length, double b) =>
        Assert.Equal(b, HexFasteners.BoltThreadB(d, length));

    [Fact]
    public void Standard_bolt_names_match_macro()
    {
        var e = Eval("iso4014", "M10", 50);
        Assert.True(e.IsValid, string.Join(" ", e.Problems));
        Assert.Equal("ISO 4014", e.Standard);
        Assert.Equal("BT_M10x1.5x50_8.8_HB", e.FileStem);
        Assert.Equal("HEX HEAD BOLT M10 x 50 - 8.8 - ISO 4014", e.Description);
        Assert.False(e.IsCustom);
        Assert.Equal(26, e.Screw!.ThreadLength);
        Assert.Equal("Modelled", e.Properties["ThreadType"]);
        Assert.Equal("1.5", e.Properties["Pitch"]);
        Assert.Equal("26.0", e.Properties["ThreadLength"]);
    }

    [Fact]
    public void Fine_pitch_switches_standard_and_shows_in_callout()
    {
        var e = Eval("iso4017", "M10", 30, pitch: 1.25);
        Assert.Equal("ISO 8676", e.Standard);
        Assert.Equal("BT_M10x1.25x30_8.8_HS", e.FileStem);
        Assert.Equal("HEX HEAD SCREW M10x1.25 x 30 - 8.8 - ISO 8676", e.Description);
        Assert.False(e.IsCustom);
    }

    [Fact]
    public void Coarse_pitch_one_is_formatted_with_decimal()
    {
        Assert.Equal("BT_M6x1.0x25_8.8_HS", Eval("iso4017", "M6", 25).FileStem);
    }

    [Fact]
    public void Non_standard_pitch_is_custom()
    {
        var e = Eval("iso4017", "M10", 30, pitch: 1.75);
        Assert.True(e.IsCustom);
        Assert.Equal("BT_M10x1.75x30_8.8_HS_CUSTOM", e.FileStem);
        Assert.Equal("Custom (based on ISO 8676)", e.Properties["Standard"]);
        Assert.EndsWith("(CUSTOM)", e.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void Grade_C_has_no_fine_pitch_and_starts_at_M5()
    {
        Assert.False(Eval("iso4018", "M4", 20).IsValid);
        var e = Eval("iso4018", "M5", 20, pitch: 0.5);
        Assert.Equal("ISO 4018", e.Standard);
        Assert.True(e.IsCustom);
        Assert.Equal("4.6", e.Screw!.Grade);
    }

    [Fact]
    public void Stainless_grade_sets_material_and_left_hand_shows_in_names()
    {
        var e = Eval("iso4017", "M8", 20, grade: "A4-80", lh: true);
        Assert.Equal("AISI 316 Stainless Steel Sheet (SS)", e.Screw!.Material);
        Assert.Equal("BT_M8x1.25x20_A4-80_HS_LH", e.FileStem);
        Assert.Equal("M8 LH", e.Properties["Thread"]);
    }

    [Fact]
    public void Unknown_grade_falls_back_to_usual()
    {
        Assert.Equal("8.8", Eval("iso4017", "M8", 20, grade: "12.9").Screw!.Grade);
    }

    [Fact]
    public void Short_bolt_suggests_fully_threaded_screw()
    {
        var e = Eval("iso4014", "M10", 25); // b = 26 > 25
        Assert.False(e.IsValid);
        Assert.NotNull(e.Suggestion);
        Assert.Equal("iso4017", e.Suggestion.TypeId);
        Assert.Contains("ISO 4017", e.Suggestion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Dimension_override_marks_custom_and_validates()
    {
        var e = Eval("iso4017", "M10", 30, dims: new() { ["s"] = 17 });
        Assert.True(e.IsCustom);
        Assert.Equal(17, e.Screw!.AcrossFlats);

        var bad = Eval("iso4017", "M10", 30, dims: new() { ["s"] = 9 });
        Assert.Contains("Head across flats must be larger than the diameter.", bad.Problems);
    }

    [Fact]
    public void Override_equal_to_standard_is_not_custom()
    {
        Assert.False(Eval("iso4017", "M10", 30, dims: new() { ["s"] = 16, ["thr"] = 30, ["tip"] = 1.65 }).IsCustom);
    }

    [Fact]
    public void Steep_chamfer_that_removes_corners_is_rejected()
    {
        var e = Eval("iso4017", "M10", 30, dims: new() { ["hexa"] = 85 });
        Assert.Contains(e.Problems, p => p.Contains("corners", StringComparison.Ordinal));
    }

    [Fact]
    public void Pitch_choices_match_macro()
    {
        var opts = HexFasteners.Options("iso4017", "M10")!;
        Assert.Equal([1.75, 1.5, 1.25, 1, 0.8], opts.Pitches.Select(p => p.Value));
        Assert.Equal(
            [PitchKind.NonStandard, PitchKind.Coarse, PitchKind.Fine, PitchKind.Fine, PitchKind.NonStandard],
            opts.Pitches.Select(p => p.Kind));
        Assert.Equal(40, opts.DefaultLength);
    }

    [Fact]
    public void Bolt_lengths_start_at_3_5d_plus_6()
    {
        var opts = HexFasteners.Options("iso4014", "M10")!;
        Assert.Equal(45, opts.Lengths[0]);   // min 41
        Assert.Equal(100, opts.Lengths[^1]); // max 10d
    }

    [Fact]
    public void Recipe_order_matches_macro_build_order()
    {
        var recipe = HexHeadRecipe.Build(Eval("iso4014", "M10", 60));
        Assert.Empty(recipe.Validate());
        Assert.Equal(["Shank", "Thread", "Tip Chamfer", "Head", "Head Chamfer", "Fastener"], recipe.Operations.Select(o => o.Name));
        var thread = Assert.IsType<ThreadFeature>(recipe.Operations[1]);
        Assert.Equal(-60, thread.StartZ);
        Assert.Equal(-60 + 26, thread.EndZ);
        Assert.True(thread.RunoutDepthMm > 0);
        Assert.Equal("Plain Carbon Steel", recipe.Material);
    }

    [Fact]
    public void Cosmetic_thread_starts_at_the_chamfer_edge()
    {
        var recipe = HexHeadRecipe.Build(Eval("iso4017", "M8", 20, thread: ThreadMode.Cosmetic));
        Assert.Equal(["Shank", "Tip Chamfer", "Cosmetic Thread", "Head", "Head Chamfer", "Fastener"], recipe.Operations.Select(o => o.Name));
        var thread = Assert.IsType<ThreadFeature>(recipe.Operations[2]);
        Assert.Equal(-20 + 1.35, thread.StartZ, precision: 9);
        Assert.Equal(0, thread.EndZ);
        Assert.Equal(0, thread.RunoutDepthMm);
    }

    [Fact]
    public void Expected_volume_only_when_exact()
    {
        var plain = HexHeadRecipe.Expected(Eval("iso4017", "M10", 30, thread: ThreadMode.None, tip: false, head: false).Screw!);
        Assert.Equal((Math.PI * 25 * 30) + (Math.Sqrt(3) / 2 * 16 * 16 * 6.4), plain.VolumeMm3!.Value, precision: 6);
        Assert.Equal(new Box3(-16 / Math.Sqrt(3), -8, -30, 16 / Math.Sqrt(3), 8, 6.4), plain.BoundsMm);

        Assert.Null(HexHeadRecipe.Expected(Eval("iso4017", "M10", 30).Screw!).VolumeMm3);
    }

    [Fact]
    public void Tip_chamfer_volume_matches_revolve_of_the_cut()
    {
        // Removed ring = cylinder band minus the cone part, cross-checked with the Pappus volume of the
        // equivalent closed profile.
        const double r = 5, c = 1.65, l = 30;
        var expected = HexHeadRecipe.Expected(Eval("iso4017", "M10", l, thread: ThreadMode.None, tip: true, head: false).Screw!);
        var chamferedShank = new RevolveProfile("S", [new(0, 0), new(-l, 0), new(-l, r - c), new(-l + c, r), new(0, r)]).Volume();
        var hex = Math.Sqrt(3) / 2 * 16 * 16 * 6.4;
        Assert.Equal(chamferedShank + hex, expected.VolumeMm3!.Value, precision: 6);
    }
}

public class FlangeBoltTests
{
    private static FastenerEvaluation Eval(string size, double length, Dictionary<string, double>? dims = null,
        ThreadMode thread = ThreadMode.Modelled, bool tip = true, bool head = true) =>
        HexFasteners.Evaluate(new FastenerRequest("iso4162", size, null, length, null, null, thread, false, tip, head, dims));

    [Fact]
    public void Flange_bolt_covers_M5_to_M16()
    {
        var type = FastenerTypes.Find("iso4162")!;
        Assert.Equal(["M5", "M6", "M8", "M10", "M12", "M14", "M16"], FastenerTypes.SizesFor(type).Select(s => s.Label));
    }

    [Fact]
    public void Flange_bolt_names_and_data()
    {
        var e = Eval("M10", 50);
        Assert.True(e.IsValid, string.Join(" ", e.Problems));
        Assert.Equal("BT_M10x1.5x50_8.8_FB", e.FileStem);
        Assert.Equal("HEX FLANGE BOLT M10 x 50 - 8.8 - ISO 4162", e.Description);
        Assert.Equal(13, e.Screw!.AcrossFlats);
        Assert.Equal(20.8, e.Screw!.FlangeDiameter);
        Assert.Equal(1.5, e.Screw!.FlangeThickness);
        Assert.Contains(e.Dimensions, d => d.Key == "dc");
    }

    [Fact]
    public void Short_flange_bolt_is_threaded_further_not_switched()
    {
        var e = Eval("M10", 25);
        Assert.True(e.IsValid, string.Join(" ", e.Problems));
        Assert.Null(e.Suggestion);
        Assert.Equal(25, e.Screw!.ThreadLength);
    }

    [Fact]
    public void Flange_rules_are_checked()
    {
        Assert.Contains("Flange diameter must be larger than the across flats.", Eval("M10", 50, new() { ["dc"] = 12 }).Problems);
        Assert.Contains("Flange thickness must be less than the head height.", Eval("M10", 50, new() { ["c"] = 10 }).Problems);
        Assert.True(Eval("M10", 50, new() { ["dc"] = 22 }).IsCustom);
    }

    [Fact]
    public void Recipe_adds_flange_after_head_and_expects_flange_extents()
    {
        var recipe = HexHeadRecipe.Build(Eval("M10", 50));
        Assert.Equal(["Shank", "Thread", "Tip Chamfer", "Head", "Flange", "Head Chamfer", "Fastener"], recipe.Operations.Select(o => o.Name));
        Assert.Equal(10.4, recipe.Expected!.BoundsMm.MaxX, precision: 9);
        Assert.Equal(10.4, recipe.Expected.BoundsMm.MaxY, precision: 9);
    }

    [Fact]
    public void Plain_flange_bolt_volume_is_exact()
    {
        var spec = Eval("M10", 50, thread: ThreadMode.None, tip: false, head: false).Screw!;
        var hex = Math.Sqrt(3) / 2 * 13 * 13;
        var expected = (Math.PI * 25 * 50) + (hex * 9.7) + (((Math.PI * 10.4 * 10.4) - hex) * 1.5);
        Assert.Equal(expected, HexHeadRecipe.Expected(spec).VolumeMm3!.Value, precision: 6);
    }
}
