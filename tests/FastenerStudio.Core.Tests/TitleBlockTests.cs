using System.Globalization;
using FastenerStudio.Core.Bearings;
using FastenerStudio.Core.Drawing;
using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Profiles;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

/// <summary>Material, treatments and finished weight on the sheet, and the volume the weight comes from.</summary>
public class TitleBlockTests
{
    private static string Material(DrawingSheet sheet) => At(sheet, 222.6, 277.6);

    private static string Heat(DrawingSheet sheet) => At(sheet, 189.25, 268.8);

    private static string Surface(DrawingSheet sheet) => At(sheet, 207.3, 283.4);

    private static string Weight(DrawingSheet sheet) => At(sheet, 274, 284.4);

    private static string At(DrawingSheet sheet, double x, double y) =>
        Assert.Single(sheet.Texts, t => t.X == x && t.Y == y).Text;

    private static DrawingSheet Fastener(FastenerRequest request) =>
        FastenerDrawing.Build(FastenerCatalog.Evaluate(request));

    private static DrawingSheet Profile(string type, string? grade = null)
    {
        var size = ProfileCatalogue.Find(type)!.Sizes[0].Label;
        return ProfileDrawingSheet.Build(ProfileEvaluator.Evaluate(new ProfileRequest(type, size, grade)));
    }

    /// <summary>Where a recipe states an exact volume, the sum must come to the same.</summary>
    [Fact]
    public void TheMeasuredVolumeMatchesEveryExactRecipe()
    {
        var checkedParts = 0;
        foreach (var type in FastenerTypes.All)
        {
            foreach (var size in FastenerTypes.SizesFor(type))
            {
                foreach (var plain in new[] { true, false })
                {
                    var e = FastenerCatalog.Evaluate(new FastenerRequest(type.Id, size.Label)
                    {
                        ThreadMode = ThreadMode.None,
                        HeadChamfer = !plain,
                        NutChamfer = !plain,
                        NutCountersink = !plain,
                    });
                    if (!e.IsValid)
                    {
                        continue;
                    }

                    var recipe = FastenerCatalog.BuildRecipe(e);
                    if (recipe.Expected!.VolumeMm3 is not { } exact)
                    {
                        continue;
                    }

                    var measured = RecipeVolume.Measure(recipe).Sum(b => b.VolumeMm3);

                    Assert.True(Math.Abs(measured - exact) < 3e-4 * exact, $"{e.FileStem}: {measured} not {exact}");
                    checkedParts++;
                }
            }
        }

        Assert.True(checkedParts > 250, $"only {checkedParts} checked");
    }

    [Fact]
    public void AThreadTakesTheCylinderBackToItsPitchDiameter()
    {
        double Volume(ThreadMode mode) => RecipeVolume.Measure(FastenerCatalog.BuildRecipe(FastenerCatalog.Evaluate(
            new FastenerRequest("iso4017", "M10") { Length = 50, ThreadMode = mode, TipChamfer = false, HeadChamfer = false })))[0].VolumeMm3;

        var pitchDiameter = 10 - (0.649519 * 1.5);
        var ring = Math.PI / 4 * (100 - (pitchDiameter * pitchDiameter)) * 50;

        Assert.Equal(ring, Volume(ThreadMode.None) - Volume(ThreadMode.Cosmetic), ring * 1e-3);
    }

    /// <summary>Loose bounds round the usual trade figures, to catch a wrong unit or a lost feature.</summary>
    [Theory]
    [InlineData("iso4017", "M10", 50, 35, 42)]
    [InlineData("iso4032", "M10", null, 9, 13)]
    [InlineData("iso7089", "M10", null, 3, 4.2)]
    [InlineData("iso4762", "M8", 25, 12, 16)]
    [InlineData("iso2338", "8", 30, 11, 12.5)]
    public void FastenerWeightIsAboutRight(string type, string size, int? length, double low, double high)
    {
        var sheet = Fastener(new FastenerRequest(type, size) { Length = length });

        var weight = Weight(sheet);

        Assert.EndsWith(" g", weight, StringComparison.Ordinal); // the unit follows the number
        Assert.InRange(double.Parse(weight[..^2], CultureInfo.InvariantCulture), low, high);
    }

    [Fact]
    public void TheWeightDoesNotDependOnHowTheThreadIsDrawn()
    {
        var weights = new[] { ThreadMode.None, ThreadMode.Cosmetic, ThreadMode.Modelled }
            .Select(mode => Weight(Fastener(new FastenerRequest("iso4014", "M12") { Length = 80, ThreadMode = mode })))
            .Distinct();

        Assert.Single(weights);
    }

    [Fact]
    public void AMaterialOfUnknownDensityHasNoWeight()
    {
        var sheet = Fastener(new FastenerRequest("iso4017", "M10") { Material = "My Special Alloy" });

        Assert.Equal("N/A", Weight(sheet));
        Assert.Equal("MY SPECIAL ALLOY", Material(sheet));
    }

    [Theory]
    [InlineData("iso4017", "M10", "8.8", "QUENCHED AND TEMPERED")]
    [InlineData("iso4017", "M10", "5.6", "N/A")]
    [InlineData("iso4017", "M10", "A2-70", "N/A")]
    [InlineData("iso4026", "M8", "45H", "QUENCHED AND TEMPERED")]
    [InlineData("iso4032", "M10", "8", "N/A")]
    [InlineData("iso4032", "M20", "8", "QUENCHED AND TEMPERED")]
    [InlineData("iso4032", "M10", "10", "QUENCHED AND TEMPERED")]
    [InlineData("iso4161", "M10", "8", "N/A")]
    [InlineData("iso4035", "M10", "04", "N/A")]
    [InlineData("iso4035", "M10", "05", "QUENCHED AND TEMPERED")]
    [InlineData("iso7089", "M10", "300 HV", "QUENCHED AND TEMPERED")]
    [InlineData("iso7089", "M10", "200 HV", "N/A")]
    [InlineData("iso8734", "8", "A-St", "THROUGH HARDENED")]
    [InlineData("iso8734", "8", "B-St", "CASE HARDENED")]
    [InlineData("iso8734", "8", "C1", "HARDENED AND TEMPERED")]
    [InlineData("iso2338", "8", "St", "N/A")]
    public void HeatTreatmentFollowsThePropertyClass(string type, string size, string grade, string expected)
    {
        var sheet = Fastener(new FastenerRequest(type, size) { Grade = grade });

        Assert.Equal(expected, Heat(sheet));
        Assert.Equal("N/A", Surface(sheet));
    }

    [Fact]
    public void AFineThreadClass8NutIsHeatTreated()
    {
        var sheet = Fastener(new FastenerRequest("iso4032", "M10") { Grade = "8", Pitch = 1.25 });

        Assert.Equal("QUENCHED AND TEMPERED", Heat(sheet));
    }

    [Theory]
    [InlineData("AU_SHS", null, "STEEL C350L0", "N/A", "N/A")]
    [InlineData("AL_SHS", null, "ALUMINIUM 6060-T5", "TEMPER T5", "N/A")]
    [InlineData("AU_DUCTR", null, "STEEL", "N/A", "GALVANISED")]
    [InlineData("AU_DUCTR", "Stainless 304", "STAINLESS STEEL 304", "N/A", "N/A")]
    [InlineData("AU_STRUT", null, "STEEL", "N/A", "PRE-GALVANISED")]
    [InlineData("AU_STRUT", "Hot-dip galvanised", "STEEL", "N/A", "HOT-DIP GALVANISED")]
    [InlineData("AU_CEE", null, "STEEL G450", "N/A", "GALVANISED Z350")]
    [InlineData("AU_CFA", null, "STEEL C450L0", "N/A", "GALVANISED")]
    [InlineData("AU_MGP", null, "TIMBER MGP10", "N/A", "N/A")]
    public void ProfileMaterialAndTreatments(string type, string? grade, string material, string heat, string surface)
    {
        var sheet = Profile(type, grade);

        Assert.Equal(material, Material(sheet));
        Assert.Equal(heat, Heat(sheet));
        Assert.Equal(surface, Surface(sheet));
    }

    [Fact]
    public void ProfileWeightIsPerMetreAndSaysWhenItIsAnEstimate()
    {
        Assert.Matches(@"^[\d.]+ g/m$", Weight(Profile("AU_SHS")));
        Assert.Matches(@"^[\d.]+ g/m EST\.$", Weight(Profile("AU_MGP")));
        Assert.Matches(@"^[\d.]+ g/m EST\.$", Weight(Profile("AL_TSLOT")));
    }

    [Fact]
    public void BearingWeightIsTheSupplierFigureOrAnUpperBound()
    {
        var sheet = BearingDrawingSheet.Build(BearingEvaluator.Evaluate(new("skf", "deep-groove", "62", 4)));

        Assert.Matches(@"^≤1\d\d g EST\.$", Weight(sheet));
        Assert.Equal("ALLOY STEEL", Material(sheet));
        Assert.Equal("N/A", Heat(sheet));
        Assert.Equal("N/A", Surface(sheet));
    }
}
