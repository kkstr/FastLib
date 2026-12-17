using FastenerStudio.Core.Gears;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

public class GearTests
{
    private static GearEvaluation Gear(string type, params (string Key, double Value)[] values) =>
        GearEvaluator.Evaluate(new GearRequest(type, values.ToDictionary(v => v.Key, v => v.Value)));

    /// <summary>A spread of gears: every kind, both hands, hubs and none, fine and coarse.</summary>
    internal static IEnumerable<GearEvaluation> Variants()
    {
        foreach (var type in GearData.Types)
        {
            yield return Gear(type.Id);
        }

        yield return Gear("spur", ("module", 1), ("teeth", 80), ("width", 8));
        yield return Gear("spur", ("module", 5), ("teeth", 21), ("width", 40), ("bore", 30), ("hubDiameter", 60), ("hubLength", 25));
        yield return Gear("spur", ("teeth", 12), ("pressureAngle", 25), ("bore", 0), ("width", 60));
        yield return Gear("helical", ("hand", -1), ("helixAngle", 30), ("teeth", 30), ("hubDiameter", 30), ("hubLength", 15));
        yield return Gear("helical", ("module", 4), ("helixAngle", 45), ("width", 12), ("bore", 0));
        yield return Gear("internal", ("module", 5), ("teeth", 40), ("width", 50), ("rim", 12));
        yield return Gear("rack", ("module", 6), ("length", 500), ("height", 40), ("width", 50));
        yield return Gear("rack", ("module", 1), ("length", 30), ("height", 8), ("width", 8));
        yield return Gear("worm", ("starts", 4), ("diameter", 30), ("bore", 0), ("length", 60), ("hand", -1));
        yield return Gear("worm", ("module", 5), ("diameter", 50), ("length", 90), ("bore", 20));
        yield return Gear("wheel", ("teeth", 60), ("starts", 2), ("width", 25), ("hubDiameter", 40), ("hubLength", 12), ("hand", -1));
        yield return Gear("wheel", ("module", 4), ("diameter", 40), ("width", 36), ("bore", 0));
    }

    [Fact]
    public void EveryKindIsValidAsOffered()
    {
        foreach (var type in GearData.Types)
        {
            var e = Gear(type.Id);

            Assert.True(e.IsValid, type.Id + ": " + string.Join(" ", e.Problems));
            Assert.Empty(e.Deviations);
        }
    }

    [Fact]
    public void EveryVariantMakesASoundRecipe()
    {
        foreach (var e in Variants())
        {
            Assert.True(e.IsValid, e.Type!.Id + ": " + string.Join(" ", e.Problems));

            var recipe = GearRecipe.Build(e);

            Assert.All(recipe.Operations, op => Assert.Empty(op.Validate()));
            Assert.True(recipe.Expected!.VolumeMm3 > 0, e.FileStem);
        }
    }

    /// <summary>The expected volumes against the toothed outline, worked out apart from the cut spaces.</summary>
    [Fact]
    public void TheVolumeIsThatOfTheToothedOutline()
    {
        foreach (var e in Variants())
        {
            var (s, kind) = (e.Sizes, e.Type!.Kind);
            var bore = Math.PI * Math.Pow(e["bore"] / 2, 2);
            var hub = e["hubDiameter"] > 0 ? (Math.PI * Math.Pow(e["hubDiameter"] / 2, 2) - bore) * e["hubLength"] : 0;
            double expected;
            switch (kind)
            {
                case GearKind.Rack:
                    continue;
                case GearKind.Internal:
                    expected = ((Math.PI * s.OutsideRadius * s.OutsideRadius) - Area(s.Form!.Outline())) * e["width"];
                    break;
                case GearKind.Wheel:
                    var width = e["width"];
                    var sum = 0.0;
                    const int Slices = 200;
                    for (var i = 0; i < Slices; i++)
                    {
                        var radius = GearRecipe.WheelRadius(s, width, width * (i + 0.5) / Slices);
                        sum += Area([.. s.Form!.Outline().Select(p => Within(p, radius))]) - bore;
                    }

                    expected = (sum * width / Slices) + hub;
                    break;
                default:
                    expected = ((Area(s.Form!.Outline()) - bore) * (kind == GearKind.Worm ? e["length"] : e["width"])) + hub;
                    break;
            }

            var actual = GearRecipe.Build(e).Expected!.VolumeMm3!.Value;
            Assert.True(Math.Abs(actual - expected) < 0.01 * expected, $"{e.FileStem}: {actual} against {expected}");
        }
    }

    [Theory]
    [InlineData(20)]
    [InlineData(21)]
    [InlineData(22)]
    [InlineData(23)]
    public void TheExtentsAreThoseOfTheTips(int teeth)
    {
        var e = Gear("spur", ("teeth", teeth));
        var points = e.Sizes.Form!.Outline();

        var box = GearRecipe.Build(e).Expected!.BoundsMm;

        Assert.Equal(points.Max(p => p.X), box.MaxX, 0.01);
        Assert.Equal(points.Min(p => p.X), box.MinX, 0.01);
        Assert.Equal(points.Max(p => p.Y), box.MaxY, 0.01);
        Assert.Equal(points.Min(p => p.Y), box.MinY, 0.01);
    }

    [Fact]
    public void TheSizesFollowTheBasicRack()
    {
        var spur = Gear("spur", ("module", 2), ("teeth", 20));
        var helical = Gear("helical", ("module", 2), ("teeth", 20), ("helixAngle", 30), ("width", 10));
        var worm = Gear("worm", ("module", 2), ("starts", 2), ("diameter", 20));
        var wheel = Gear("wheel", ("module", 2), ("teeth", 30), ("diameter", 20));

        Assert.Equal((20, 22, 17.5), (spur.Sizes.PitchRadius, spur.Sizes.TipRadius, spur.Sizes.RootRadius));
        Assert.Equal(20 / Math.Cos(Math.PI / 6), helical.Sizes.PitchRadius, 9);
        Assert.Equal(4 * Math.PI, worm.Sizes.Lead, 9);
        Assert.Equal(40, wheel.Sizes.CentreDistance, 9);
    }

    [Theory]
    [InlineData("spur", "bore", 40, "bore is too big")]
    [InlineData("spur", "teeth", 4, "from 6 to 200")]
    [InlineData("spur", "teeth", 20.5, "whole number")]
    [InlineData("spur", "pressureAngle", 22, "not one of the choices")]
    [InlineData("helical", "helixAngle", 0, "from 1° to 45°")]
    [InlineData("internal", "teeth", 12, "from 20 to 200")]
    [InlineData("rack", "height", 3, "height must be at least")]
    [InlineData("worm", "diameter", 8, "too small")]
    [InlineData("worm", "length", 2, "at least one lead")]
    [InlineData("wheel", "teeth", 10, "from 17 to 200")]
    [InlineData("spur", "module", double.NaN, "must be a number")]
    public void WhatCantBeMadeIsSaid(string type, string field, double value, string words)
    {
        var e = Gear(type, (field, value));

        Assert.False(e.IsValid);
        Assert.Contains(e.Problems, p => p.Contains(words, StringComparison.Ordinal));
        Assert.Throws<ArgumentException>(() => GearRecipe.Build(e));
    }

    [Fact]
    public void UnusualChoicesAreOnlyNoted()
    {
        var module = Gear("spur", ("module", 2.2));
        var undercut = Gear("spur", ("teeth", 10));
        var odd = Gear("rack", ("length", 100));

        Assert.All(new[] { module, undercut, odd }, e =>
        {
            Assert.True(e.IsValid);
            Assert.Single(e.Deviations);
        });
    }

    [Fact]
    public void NamesSayWhatMakesAGearDifferent()
    {
        var plain = Gear("spur");
        var other = GearEvaluator.Evaluate(new GearRequest("spur", new Dictionary<string, double> { ["pressureAngle"] = 25, ["bore"] = 0 }, "brass"));
        var typed = GearEvaluator.Evaluate(new GearRequest("spur", Material: " AISI 1045 Steel, cold drawn "));

        Assert.Equal("SPUR_M2_Z20_B20_BORE10", plain.FileStem);
        Assert.Equal("SPUR_M2_Z20_B20_PA25_BRASS", other.FileStem);
        Assert.Equal("AISI 1045 Steel, cold drawn", typed.Material);
        Assert.EndsWith("_AISI-1045-STEEL-COLD-DRAWN", typed.FileStem, StringComparison.Ordinal);
    }

    private static PlanePoint Within(PlanePoint p, double radius)
    {
        var scale = Math.Min(1, radius / Math.Sqrt((p.X * p.X) + (p.Y * p.Y)));
        return new PlanePoint(p.X * scale, p.Y * scale);
    }

    private static double Area(IReadOnlyList<PlanePoint> points)
    {
        var sum = 0.0;
        for (var i = 0; i < points.Count; i++)
        {
            var (a, b) = (points[i], points[(i + 1) % points.Count]);
            sum += (a.X * b.Y) - (b.X * a.Y);
        }

        return Math.Abs(sum) / 2;
    }
}
