using FastenerStudio.Core.Tools;

namespace FastenerStudio.Core.Tests;

// Expected deviations come from the standard's own tables and worked examples (ISO 286-1:1988 tables 1 to 3,
// IS 919 Part 1), not from the program's data.
public class LimitsAndFitsTests
{
    [Theory]
    [InlineData(25, "H7", 21, 0)]
    [InlineData(25, "K7", 6, -15)]     // the standard's example: K7 at 18 to 30 mm, ES = -2 + 8
    [InlineData(25, "S6", -31, -44)]   // the standard's example: S6 at 18 to 30 mm, ES = -35 + 4
    [InlineData(10, "H7", 15, 0)]
    [InlineData(100, "H8", 54, 0)]
    [InlineData(4, "H7", 12, 0)]       // IT7 of 3 to 6 mm
    [InlineData(40, "P7", -17, -42)]
    [InlineData(25, "D9", 117, 65)]    // EI = +65, IT9 = 52
    [InlineData(25, "G7", 28, 7)]      // EI = +7, IT7 = 21
    public void HoleLimits(double size, string code, double upper, double lower)
    {
        Assert.True(LimitsAndFits.TryParse(code, out var letter, out var grade));
        var zone = LimitsAndFits.Hole(size, letter, grade, out var problem);
        Assert.Null(problem);
        Assert.Equal(upper, zone!.Upper, 6);
        Assert.Equal(lower, zone.Lower, 6);
    }

    [Theory]
    [InlineData(25, "g6", -7, -20)]
    [InlineData(25, "h6", 0, -13)]
    [InlineData(40, "p6", 42, 26)]
    [InlineData(25, "k6", 15, 2)]
    [InlineData(25, "n6", 28, 15)]
    [InlineData(25, "f7", -20, -41)]
    [InlineData(50, "s6", 59, 43)]
    [InlineData(100, "u6", 146, 124)]
    [InlineData(25, "js6", 6.5, -6.5)]
    [InlineData(3, "h9", 0, -25)]
    [InlineData(10, "d9", -40, -76)]   // es = -40, IT9 = 36
    [InlineData(60, "r6", 60, 41)]     // 50-65: ei = +41, IT6 = 19
    public void ShaftLimits(double size, string code, double upper, double lower)
    {
        Assert.True(LimitsAndFits.TryParse(code, out var letter, out var grade));
        var zone = LimitsAndFits.Shaft(size, letter, grade, out var problem);
        Assert.Null(problem);
        Assert.Equal(upper, zone!.Upper, 6);
        Assert.Equal(lower, zone.Lower, 6);
    }

    [Fact]
    public void ClearanceFit()
    {
        var fit = LimitsAndFits.Evaluate(25, "H7", "g6");
        Assert.True(fit.IsValid);
        Assert.Equal("Clearance fit", fit.Kind);
        Assert.Equal(7, fit.MinClearance, 6);
        Assert.Equal(41, fit.MaxClearance, 6);
        Assert.Equal(25.021, fit.HoleMax, 6);
        Assert.Equal(24.98, fit.ShaftMin, 6);
    }

    [Fact]
    public void InterferenceAndTransitionFits()
    {
        Assert.Equal("Interference fit", LimitsAndFits.Evaluate(40, "H7", "p6").Kind);
        Assert.Equal("Transition fit", LimitsAndFits.Evaluate(25, "H7", "k6").Kind);
    }

    [Fact]
    public void EveryCommonFitCanBeWorkedOut()
    {
        foreach (var (hole, shaft) in LimitsAndFits.CommonFits)
        {
            foreach (var size in new[] { 1.0, 3, 5, 12, 25, 60, 150, 300, 500 })
            {
                var fit = LimitsAndFits.Evaluate(size, hole, shaft);
                Assert.True(fit.IsValid, $"{size} {hole}/{shaft}: {string.Join(" ", fit.Problems)}");
                Assert.True(fit.Hole!.Upper > fit.Hole.Lower && fit.Shaft!.Upper > fit.Shaft.Lower);
            }
        }
    }

    [Fact]
    public void ZeroSizedStepsUseTheirOwnFirstRow()
    {
        // 3 mm is in the first step, which has no delta: M7 = -2, N7 = -4, P7 = -6
        Assert.Equal(-2, LimitsAndFits.Hole(3, "M", 7, out _)!.Upper);
        Assert.Equal(-4, LimitsAndFits.Hole(3, "N", 7, out _)!.Upper);
        Assert.Equal(-6, LimitsAndFits.Hole(3, "P", 7, out _)!.Upper);
    }

    [Fact]
    public void RefusesWhatItCannotWorkOut()
    {
        Assert.False(LimitsAndFits.Evaluate(0, "H7", "g6").IsValid);
        Assert.False(LimitsAndFits.Evaluate(501, "H7", "g6").IsValid);
        Assert.False(LimitsAndFits.Evaluate(25, "h7", "g6").IsValid);   // a hole is a capital
        Assert.False(LimitsAndFits.Evaluate(25, "H7", "G6").IsValid);   // a shaft is small
        Assert.False(LimitsAndFits.Evaluate(25, "H", "g6").IsValid);
        Assert.False(LimitsAndFits.Evaluate(25, "H19", "g6").IsValid);
    }

    [Fact]
    public void HoleSizesFollowISO273()
    {
        var m8 = HoleSizes.Answer("M8", null)!;
        Assert.Equal((8.4, 9.0, 10.0), (m8.Fine, m8.Medium, m8.Coarse));
        Assert.Equal(1.25, m8.Pitch);
        Assert.Equal(6.8, m8.TapDrill);
        Assert.Null(HoleSizes.Answer("M99", null));
        // every size the program offers has a figure
        foreach (var size in HoleSizes.Sizes)
        {
            Assert.NotNull(HoleSizes.Answer(size.Label, null)!.Medium);
        }
    }
}
