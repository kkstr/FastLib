using FastenerStudio.Core.Search;

namespace FastenerStudio.Core.Tests;

public class PartSearchTests
{
    [Fact]
    public void SocketScrewBySizeAndLength()
    {
        var hit = PartSearch.Find("M8x30 socket")[0];
        Assert.Equal("iso4762", hit.TypeId);
        Assert.Equal("M8", hit.Size);
        Assert.Equal(30, hit.Length);
        Assert.Equal("bolts", hit.Page);
    }

    [Theory]
    [InlineData("allen m6x20", "iso4762")]
    [InlineData("iso 4762 M10", "iso4762")]
    [InlineData("grub screw m5x8", "iso4029")]
    [InlineData("nyloc m10", "iso7040")]
    [InlineData("hex nut M12", "iso4032")]
    [InlineData("washer m8", "iso7089")]
    [InlineData("csk 6x16", "iso10642")]
    public void FindsByCommonNames(string query, string typeId)
    {
        var results = PartSearch.Find(query);
        Assert.Contains(results, r => r.TypeId == typeId);
    }

    [Fact]
    public void ADowelPinTakesAPlainDiameter()
    {
        var hit = PartSearch.Find("dowel 6x30").First(r => r.TypeId == "iso2338");
        Assert.Equal("6", hit.Size);
        Assert.Equal(30, hit.Length);
        Assert.Equal("misc", hit.Page);
    }

    [Fact]
    public void ASizeThatDoesNotExistFindsNothing() => Assert.Empty(PartSearch.Find("socket m99x30"));

    [Fact]
    public void APitchIsCarried() => Assert.Equal(1.25, PartSearch.Find("hex bolt m10x1.25x40").First(r => r.TypeId == "iso4014").Pitch);

    [Fact]
    public void NutsAndWashersHaveNoLength()
    {
        var nut = PartSearch.Find("hex nut m8x30").First(r => r.TypeId == "iso4032");
        Assert.Null(nut.Length);
        Assert.Equal("nuts", nut.Page);
    }

    [Fact]
    public void MiscHardwareAndToolsAreFoundByWords()
    {
        Assert.Contains(PartSearch.Find("circlip"), r => r.Kind == "misc" && r.TypeId == "din471");
        Assert.Contains(PartSearch.Find("o-ring"), r => r.TypeId == "iso3601");
        Assert.Contains(PartSearch.Find("torque"), r => r is { Kind: "tool", TypeId: "joint" });
        Assert.Contains(PartSearch.Find("h7 tolerance"), r => r.TypeId == "fit");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("zzzzzz")]
    public void NothingForNothing(string query) => Assert.Empty(PartSearch.Find(query));

    [Fact]
    public void ResultsAreLimited() => Assert.True(PartSearch.Find("m8").Count <= PartSearch.MaxResults);
}
