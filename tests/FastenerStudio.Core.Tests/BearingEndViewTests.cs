using FastenerStudio.Core.Bearings;
using FastenerStudio.Core.Drawing;

namespace FastenerStudio.Core.Tests;

public class BearingEndViewTests
{
    // Lines cut short where something hides the rest are the only open ones of the visible style
    private static int PartLines(string type, string series, string closure)
    {
        var bearing = BearingEvaluator.Evaluate(new BearingRequest("skf", type, series, 4, closure, Internals: true, Seals: true));
        Assert.True(bearing.IsValid, string.Join(" ", bearing.Problems));
        return BearingDrawingSheet.Build(bearing).Paths
            .Count(p => p.Style == LineStyle.Visible && !p.Data.EndsWith('z'));
    }

    [Theory]
    [InlineData("deep-groove", "62")]
    [InlineData("angular-contact", "72")]
    [InlineData("cylindrical-nu", "2")]
    public void An_open_bearing_shows_its_rolling_elements_between_the_rings_and_the_cage(string type, string series) =>
        Assert.True(PartLines(type, series, "open") >= 12);

    [Fact]
    public void Seals_hide_everything_behind_them() => Assert.Equal(0, PartLines("deep-groove", "62", "seals"));

    [Fact]
    public void The_washer_of_a_thrust_bearing_hides_its_balls() => Assert.Equal(0, PartLines("thrust", "512", "open"));
}
