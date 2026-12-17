using FastenerStudio.Core.Bearings;
using FastenerStudio.Core.Drawing;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

/// <summary>The standard bearings built with their insides.</summary>
public class BearingDetailTests
{
    public static IEnumerable<BearingRequest> Every() =>
        from supplier in BearingSupplier.All
        from type in BearingData.Types
        from series in type.Series
        from size in series.Sizes
        from closure in supplier.ClosuresFor(type)
        select new BearingRequest(supplier.Id, type.Id, series.Key, size.BoreCode, closure.Id, Internals: true, Seals: true);

    [Fact]
    public void EverySizeHasRingsElementsAndACageInsideItsBoundary()
    {
        foreach (var request in Every())
        {
            var evaluation = BearingEvaluator.Evaluate(request);
            var (_, model) = BearingDetail.Build(evaluation);
            var name = evaluation.FileStem;

            Assert.False(model.Envelope, name);
            Assert.True(model.Recipe.Operations.OfType<PatternedRevolve>().Any(p => p.CutsFrom is null), name + ": no balls or rollers");
            Assert.True(model.Recipe.Operations.OfType<RevolveProfile>().Any(p => p.Name.StartsWith("Cage", StringComparison.Ordinal)), name + ": no cage");
            var seals = model.Recipe.Operations.OfType<RevolveProfile>()
                .Count(p => p.Name.StartsWith("Seal ", StringComparison.Ordinal) || p.Name.StartsWith("Shield ", StringComparison.Ordinal));
            Assert.True(seals == (request.Closure == "open" ? 0 : 2), name + $": {seals} seals");

            var box = model.Recipe.Expected!.BoundsMm;
            Assert.True(Math.Abs(box.MaxX - (evaluation.Outside / 2)) < 0.01 && box.MaxX - box.MinX <= evaluation.Outside + 0.02, name + ": D");
            Assert.True(Math.Abs(box.MaxY - box.MinY - evaluation.Width) < 0.01, name + ": width");
        }
    }

    [Fact]
    public void ItIsNamedApartFromTheEnvelope()
    {
        var recipe = BearingRecipe.Build(BearingEvaluator.Evaluate(new("skf", "deep-groove", "62", 4, "seals", Internals: true, Seals: true)));

        Assert.Equal("SKF_6204-2RS1_DETAIL", recipe.FileStem);
        Assert.Equal("6204-2RS1", recipe.Name);
        Assert.Equal("Representative detail", recipe.Properties["Model"]);
        Assert.EndsWith("(REPRESENTATIVE)", recipe.Properties["Description"], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void EitherOptionAloneBuildsTheRings(bool internals, bool seals)
    {
        var evaluation = BearingEvaluator.Evaluate(new("skf", "deep-groove", "62", 4, "seals", Internals: internals, Seals: seals));
        var recipe = BearingRecipe.Build(evaluation);

        Assert.Equal("SKF_6204-2RS1_DETAIL", recipe.FileStem);
        Assert.Equal(internals, recipe.Operations.OfType<PatternedRevolve>().Any());
        Assert.NotEmpty(BearingDrawingSheet.Build(evaluation).Paths);
    }

    [Fact]
    public void NeitherOptionIsThePlainEnvelope()
    {
        var recipe = BearingRecipe.Build(BearingEvaluator.Evaluate(new("skf", "deep-groove", "62", 4, "seals")));

        Assert.Equal("SKF_6204-2RS1_SIMPLE", recipe.FileStem);
        Assert.Single(recipe.Operations.OfType<RevolveProfile>());
    }

    [Fact]
    public void ACadWithoutPatternsGetsRingsAndSeals()
    {
        var recipe = BearingRecipe.Build(
            BearingEvaluator.Evaluate(new("nsk", "deep-groove", "62", 4, "noncontact", Internals: true, Seals: true)), internals: false);

        Assert.Empty(recipe.Operations.OfType<PatternedRevolve>());
        Assert.Equal(4, recipe.Operations.OfType<RevolveProfile>().Count()); // two rings, two seals
    }

    [Fact]
    public void EverySizeHasADetailedDrawing()
    {
        foreach (var request in Every().Where(r => r.Supplier == "skf"))
        {
            var sheet = BearingDrawingSheet.Build(BearingEvaluator.Evaluate(request));

            Assert.Contains(sheet.Paths, p => p.Style == LineStyle.Section);
        }
    }
}
