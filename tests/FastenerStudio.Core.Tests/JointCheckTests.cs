using FastenerStudio.Core.Tools;

namespace FastenerStudio.Core.Tests;

// Stress areas and test loads are the published ones (Bossard F-004 and Engineering Toolbox: M6 20.1, M8 36.6,
// M10 58.0, M12 84.3 mm²; M8 class 8.8 proof load 21 200 N), not the program's own.
public class JointCheckTests
{
    [Theory]
    [InlineData(6, 1.0, 20.1)]
    [InlineData(8, 1.25, 36.6)]
    [InlineData(10, 1.5, 58.0)]
    [InlineData(12, 1.75, 84.3)]
    public void StressAreaMatchesTheTables(double d, double pitch, double expected) =>
        Assert.Equal(expected, JointCheck.StressArea(d, pitch), 0.1);

    private static JointRequest Request(string size = "M8", string cls = "8.8", string kind = "nut", double grip = 20,
        bool head = false, bool nut = false, string? material = null, double use = 0.75, double k = 0.2) =>
        new(size, null, cls, kind, grip, head, nut, material, use, k);

    [Fact]
    public void LoadsFollowTheTestStress()
    {
        var r = JointCheck.Evaluate(Request("M8", "10.9", use: 1));
        Assert.True(r.IsValid);
        // 830 MPa x 36.6 mm² = 30.4 kN (Engineering Toolbox: M8 10.9 proof load 30 400 N)
        Assert.Equal(30400.0, r.TestLoad, 150.0);
        Assert.Equal(r.TestLoad, r.Preload, 6);
    }

    [Fact]
    public void TorqueIsKTimesPreloadTimesDiameter()
    {
        var r = JointCheck.Evaluate(Request("M10", "8.8", use: 0.75, k: 0.2));
        Assert.Equal(0.2 * r.Preload * 10 / 1000, r.Torque, 9);
        Assert.Equal(0.75 * 580 * r.StressArea, r.Preload, 6);
    }

    [Fact]
    public void ThroughBoltLengthAddsWasherNutAndProtrusion()
    {
        // M8: nut 6.8, washer 1.6 (ISO 7089), 2 pitches = 2.5
        var r = JointCheck.Evaluate(Request("M8", grip: 20, head: true, nut: true));
        Assert.Equal(20 + 1.6 + 1.6 + 6.8 + 2.5, r.RequiredLength, 6);
        Assert.Equal(35, r.StandardLength);
    }

    [Fact]
    public void TappedHoleLengthAddsTheEngagement()
    {
        var steel = JointCheck.Evaluate(Request("M8", kind: "tapped", grip: 20, material: "steel"));
        var aluminium = JointCheck.Evaluate(Request("M8", kind: "tapped", grip: 20, material: "aluminium"));
        Assert.Equal(8, steel.Engagement, 6);
        Assert.Equal(16, aluminium.Engagement, 6);
        Assert.Equal(28, steel.RequiredLength, 6);
        Assert.Equal(30, steel.StandardLength);
    }

    [Fact]
    public void RefusesIncompleteOrSillyInput()
    {
        Assert.False(JointCheck.Evaluate(Request(size: "M99")).IsValid);
        Assert.False(JointCheck.Evaluate(Request(cls: "99.9")).IsValid);
        Assert.False(JointCheck.Evaluate(Request(grip: 0)).IsValid);
        Assert.False(JointCheck.Evaluate(Request(use: 1.5)).IsValid);
        Assert.False(JointCheck.Evaluate(Request(kind: "tapped", material: null)).IsValid);
    }

    [Fact]
    public void WarnsAboutAHighShareOfTheTestLoad() =>
        Assert.Contains(JointCheck.Evaluate(Request(use: 0.95)).Warnings, w => w.Contains("90 %", StringComparison.Ordinal));

    [Fact]
    public void EveryClassAndSizeCanBeWorkedOut()
    {
        foreach (var size in HoleSizes.Sizes)
        {
            foreach (var cls in JointCheck.Classes)
            {
                var r = JointCheck.Evaluate(Request(size.Label, cls.Id, grip: 15));
                Assert.True(r.IsValid, $"{size.Label} {cls.Id}");
                Assert.True(r.Torque > 0 && r.StressArea > 0);
            }
        }
    }
}
