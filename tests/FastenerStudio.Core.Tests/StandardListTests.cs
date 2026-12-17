using FastenerStudio.Core.Bearings;
using FastenerStudio.Core.Bearings.Catalogue;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

public class StandardListTests
{
    private static readonly StandardList Nsk = new("nsk");

    [Fact]
    public void ItHoldsEveryStandardBearingOnce()
    {
        var expected = BearingData.Types.Sum(t => t.Series.Sum(s => s.Sizes.Count) * BearingSupplier.Find("nsk")!.ClosuresFor(t).Count);
        var all = Nsk.Search(new CatalogueQuery(Take: 500));

        Assert.Equal(expected, Nsk.Count);
        Assert.Equal(expected, all.Total);
        Assert.Equal(expected, Nsk.Chapters().Sum(c => c.Styles.Sum(s => s.Count)));
    }

    [Fact]
    public void ItIsSearchedAsTheCatalogueIs()
    {
        var found = Nsk.Search(new CatalogueQuery(Text: "6204"));

        Assert.Equal(["6204", "6204DDU", "6204VV", "6204ZZ"], found.Items.Select(i => i.Designation).Order(StringComparer.Ordinal));
        Assert.Equal(2, Nsk.Search(new CatalogueQuery(Text: "6204", Closure: "seals")).Total); // contact and non-contact
        Assert.All(Nsk.Search(new CatalogueQuery(Chapter: 5, Take: 500)).Items, i => Assert.Equal(BearingKind.Thrust, BearingData.Types.First(t => t.Id == Request(i).TypeId).Kind));
    }

    [Fact]
    public void EveryBearingOfItIsDrawnAndBuiltWithRings()
    {
        foreach (var item in Nsk.Search(new CatalogueQuery(Take: 500)).Items)
        {
            var request = Request(item);
            var evaluation = BearingEvaluator.Evaluate(request);

            Assert.True(evaluation.IsValid, item.Designation);
            Assert.Equal(item.Designation, evaluation.Designation);
            Assert.True(BearingRecipe.Build(evaluation).Operations.OfType<RevolveProfile>().Count() >= 2, item.Designation);
        }
    }

    [Fact]
    public void ABearingSaysItsSizesAndItsNeighbours()
    {
        var item = Nsk.Search(new CatalogueQuery(Text: "6204ZZ")).Items.Single();
        var (detail, _) = Nsk.Find(item.Table, item.Row, item.Index)!.Value;

        Assert.Equal(["20", "47", "14"], detail.Figures.Take(3).Select(f => f.Value));
        Assert.Equal(3, detail.SameLine.Count);
        Assert.Null(Nsk.Find(999, 0, 0));
    }

    private static BearingRequest Request(CatalogueItem item) => Nsk.Find(item.Table, item.Row, item.Index)!.Value.Request;
}
