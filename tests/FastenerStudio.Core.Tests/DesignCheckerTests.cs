using FastenerStudio.Core.Bearings;
using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Profiles;

namespace FastenerStudio.Core.Tests;

public class DesignCheckerTests
{
    private static FastenerEvaluation Check(string type, string size, double? length = null, double? pitch = null) =>
        FastenerCatalog.Evaluate(new FastenerRequest(type, size, pitch, length));

    [Fact]
    public void EveryStandardPartIsBuildableAndMatches()
    {
        var wrong = new List<string>();
        foreach (var type in FastenerTypes.All)
        {
            foreach (var size in FastenerTypes.SizesFor(type))
            {
                var lengths = FastenerCatalog.Options(type.Id, size.Label)!.Lengths;
                foreach (var length in lengths.Count == 0 ? [null] : lengths.Select(l => (double?)l))
                {
                    var e = Check(type.Id, size.Label, length);
                    // A few of the shortest set screws are too short for their own socket and point.
                    var tooShortSetScrew = type.IsSetScrew && e.Problems.Count == 1
                        && e.Problems[0].StartsWith("Too short: the socket", StringComparison.Ordinal);
                    if ((!e.IsValid && !tooShortSetScrew) || e.Deviations.Count > 0)
                    {
                        wrong.Add($"{type.Id} {size.Label} x {length}: {string.Join(" ", e.Problems.Concat(e.Deviations))}");
                    }
                }
            }
        }

        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong.Take(20)));
    }

    [Theory]
    [InlineData("iso4017", "M2", 0.2)]
    [InlineData("iso4017", "M10", 1.0)]
    [InlineData("iso4762", "M8", 2.0)]
    [InlineData("iso7380-1", "M6", 1.5)]
    [InlineData("iso10642", "M10", 7.0)]
    public void ALengthShorterThanTheChamferAndOneTurnCannotBeBuilt(string type, string size, double length)
    {
        var e = Check(type, size, length);
        Assert.False(e.IsValid);
        Assert.Contains(e.Problems, p => p.StartsWith("Too short", StringComparison.Ordinal)
            || p.StartsWith("Countersunk length", StringComparison.Ordinal));
    }

    [Fact]
    public void TheMinimumNamedInTheMessageCanBeBuilt()
    {
        var e = Check("iso4017", "M2", 0.2);
        Assert.Equal(["Too short: 0.2 mm can't take the 0.4 mm tip chamfer and one pitch of thread. At least 0.8 mm is needed."], e.Problems);
        Assert.True(Check("iso4017", "M2", 0.8).IsValid);
    }

    [Fact]
    public void LengthsThatAreNotStandardAreWarnedAbout()
    {
        var between = Check("iso4017", "M10", 22);
        Assert.True(between.IsValid);
        Assert.Equal(["Length 22 mm is not a standard length: the nearest are 20 and 25 mm."], between.Deviations);
        Assert.Contains("outside the range", Assert.Single(Check("iso4017", "M10", 150).Deviations), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryOtherDepartureIsWarnedAbout()
    {
        var e = FastenerCatalog.Evaluate(new FastenerRequest("iso4017", "M10", 1.75, 40, "8.8", "AISI 304", ThreadMode.None,
            TipChamfer: false, HeadChamfer: false, Dimensions: new Dictionary<string, double> { [DimensionKeys.AcrossFlats] = 17 }));
        Assert.True(e.IsValid);
        Assert.Contains(e.Deviations, d => d.StartsWith("Pitch 1.75 is not a standard pitch for M10", StringComparison.Ordinal));
        Assert.Contains("Head across flats s (mm): 17, standard is 16.", e.Deviations);
        Assert.Contains("Material is AISI 304; grade 8.8 is normally Plain Carbon Steel.", e.Deviations);
        Assert.Contains("No thread on the model.", e.Deviations);
        Assert.Contains("Tip chamfer is left off the model.", e.Deviations);
        Assert.Contains("Head chamfer is left off the model.", e.Deviations);
    }

    [Fact]
    public void FarPastTheLongestStandardLengthCannotBeBuilt()
    {
        // M10 ISO 4017: standard up to 100 mm, so up to 200 mm is built with a warning.
        Assert.True(Check("iso4017", "M10", 200).IsValid);
        var e = Check("iso4017", "M10", 5000);
        Assert.Equal(["Too long: the longest standard M10 is 100 mm, and this program builds up to 200 mm."], e.Problems);
        Assert.Empty(e.Deviations);
        Assert.False(Check("iso2338", "6", 500).IsValid);
    }

    [Fact]
    public void AThreadLengthThatDoesNotFitIsWarnedAbout()
    {
        var e = FastenerCatalog.Evaluate(new FastenerRequest("iso4017", "M10", Length: 30,
            Dimensions: new Dictionary<string, double> { [DimensionKeys.ThreadLength] = 100 }));
        Assert.Contains("A 100 mm thread length doesn't fit: built with 30 mm.", e.Deviations);
    }

    [Fact]
    public void ChangedBearingAndProfileSizesAreWarnedAbout()
    {
        var standard = new BearingRequest("skf", "deep-groove", "62", 4);
        Assert.Empty(BearingEvaluator.Evaluate(standard).Deviations);
        var changed = BearingEvaluator.Evaluate(standard with { Dimensions = new Dictionary<string, double> { ["B"] = 15 } });
        Assert.Equal(["Width B: 15, standard is 14."], changed.Deviations);

        foreach (var type in ProfileCatalogue.Types)
        {
            foreach (var size in type.Sizes)
            {
                Assert.Empty(ProfileEvaluator.Evaluate(new ProfileRequest(type.Key, size.Label)).Deviations);
            }
        }

        var first = ProfileCatalogue.Types[0];
        var plain = ProfileEvaluator.Evaluate(new ProfileRequest(first.Key, first.Sizes[0].Label));
        var other = ProfileEvaluator.Evaluate(new ProfileRequest(first.Key, first.Sizes[0].Label,
            Dimensions: new Dictionary<string, double> { [plain.Dimensions[0].Key] = plain.Dimensions[0].Value + 1 }));
        Assert.Single(other.Deviations);
    }
}
