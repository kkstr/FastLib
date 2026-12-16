using FastenerStudio.Core;

namespace FastenerStudio.Core.Tests;

public class UnitsTests
{
    [Theory]
    [InlineData(1.0, 0.001)]
    [InlineData(24.0, 0.024)]
    [InlineData(0.0, 0.0)]
    public void MmToMetres_converts(double mm, double metres) =>
        Assert.Equal(metres, Units.MmToMetres(mm), precision: 12);

    [Fact]
    public void Round_trip_is_stable() =>
        Assert.Equal(7.95, Units.MetresToMm(Units.MmToMetres(7.95)), precision: 12);
}
