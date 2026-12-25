using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FastenerStudio.Core.Profiles;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

public class ProfileTests
{
    private static ProfileEvaluation Evaluate(string type, string size, params (string Key, double Value)[] dimensions) =>
        ProfileEvaluator.Evaluate(new ProfileRequest(type, size,
            Dimensions: dimensions.ToDictionary(d => d.Key, d => d.Value)));

    private static string Property(ProfileEvaluation e, string name) => e.Properties.Single(p => p.Name == name).Value;

    private static double Number(string text) => double.Parse(text.Split(' ')[0], CultureInfo.InvariantCulture);

    [Fact]
    public void CatalogueIsTheMacrosCatalogueUnchanged()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "FastLib.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        var macro = File.ReadAllText(Path.Combine(folder.FullName, "reference", "vba", "ProfileGenerator.bas"), Encoding.Latin1);
        var fromMacro = Regex.Matches(macro, "^\\s*s = s & \"((?:[^\"]|\"\")*)\" & vbLf", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value.Replace("\"\"", "\"", StringComparison.Ordinal))
            .ToList();
        var embedded = File.ReadAllLines(Path.Combine(folder.FullName, "src", "FastenerStudio.Core", "Profiles", "catalogue.txt"));

        Assert.Equal(fromMacro, embedded);
        Assert.Equal(88, ProfileCatalogue.Types.Count);
        Assert.Equal(1446, ProfileCatalogue.Types.Sum(t => t.Sizes.Count));
    }

    [Fact]
    public void EveryCatalogueSizeIsValidAndMakesAClosedSketch()
    {
        var problems = new List<string>();
        foreach (var type in ProfileCatalogue.Types)
        {
            Assert.NotEmpty(ProfileShapes.Keys(type.Shape));
            foreach (var size in type.Sizes)
            {
                var e = ProfileEvaluator.Evaluate(new ProfileRequest(type.Key, size.Label));
                if (!e.IsValid)
                {
                    problems.Add($"{type.Key} {size.Label}: {e.Problems[0]}");
                    continue;
                }

                var recipe = ProfileRecipe.Build(e);
                var sketch = Assert.IsType<ProfileSketch>(Assert.Single(recipe.Operations));
                Assert.Empty(recipe.Validate());
                foreach (var loop in sketch.Loops.Where(l => l.Curves[0] is not SketchCircleCurve))
                {
                    var ends = loop.Curves.Select(c => c switch
                    {
                        SketchLineCurve l => (l.From, l.To),
                        SketchArcCurve a => (a.From, a.To),
                        _ => throw new InvalidOperationException("Circle inside a loop"),
                    }).ToList();
                    for (var i = 0; i < ends.Count; i++)
                    {
                        var next = ends[(i + 1) % ends.Count].From;
                        var gap = Math.Abs(ends[i].To.X - next.X) + Math.Abs(ends[i].To.Y - next.Y);
                        Assert.True(gap < 0.00001, $"{type.Key} {size.Label}: open outline ({gap})");
                    }
                }

                // The sampled area (section properties) and the exact one (member volume) agree
                var bare = ProfileShapes.Build(type.Shape, k => Value(type, size, k), withInsulation: false);
                Assert.Equal(1, ProfileGeometry.ExactArea(bare.Loops) / e.AreaMm2, 2);
            }
        }

        Assert.Empty(problems);
    }

    private static double Value(ProfileType type, ProfileSize size, string key)
    {
        var i = ProfileShapes.Keys(type.Shape).ToList().IndexOf(key);
        return i < 0 || i >= size.Values.Count ? 0 : size.Values[i] * (key == "slope" ? 1 : type.UnitFactor);
    }

    /// <summary>Hot-rolled and pipe sizes are named by their mass, so the geometry can be checked against
    /// the published figure for every one of them.</summary>
    [Theory]
    [InlineData("AU_UB", "UB", 0.03, 1.0)]
    [InlineData("AU_UC", "UC", 0.03, 1.0)]
    [InlineData("US_W", "x", 0.04, 1.488164)]
    public void SectionMassMatchesTheSizeName(string type, string separator, double tolerance, double kgPerMetre)
    {
        foreach (var size in ProfileCatalogue.Find(type)!.Sizes)
        {
            var e = ProfileEvaluator.Evaluate(new ProfileRequest(type, size.Label));
            var named = double.Parse(size.Label[(size.Label.IndexOf(separator, StringComparison.Ordinal) + separator.Length)..],
                CultureInfo.InvariantCulture) * kgPerMetre;
            Assert.True(Math.Abs((e.MassPerMetreKg!.Value / named) - 1) <= tolerance,
                $"{size.Label}: {e.MassPerMetreKg:0.##} kg/m against {named:0.##}");
        }
    }

    [Fact]
    public void SquareHollowSectionMatchesPublishedValues()
    {
        var e = Evaluate("AU_SHS", "50 x 50 x 3.0");

        Assert.Equal("SHS 50 x 50 x 3.0", e.Description);
        Assert.Equal("50x50x3.0_SHS_AS-NZS1163", e.FileStem);
        Assert.Equal("50x50x3.0", e.EarlierFileStem);
        Assert.Equal(("AS-NZS", "SHS"), (e.RegionFolder, e.TypeFolder));
        Assert.Equal("AS/NZS 1163", e.Standard);
        Assert.Equal("C350L0", e.Grade);
        Assert.Equal(541, e.AreaMm2, 0); // Austube Mills: 541 mm2, 4.25 kg/m
        Assert.InRange(e.MassPerMetreKg!.Value, 4.23, 4.27);
        Assert.Equal(0.195, Number(Property(e, "Ix")), 3);
        Assert.Equal("at the centroid", Property(e, "ShearCentre"));
        Assert.Equal("50.0 mm", Property(e, "Dim_B"));
        Assert.DoesNotContain(e.Properties, p => p.Name is "Iu" or "PrincipalAngle");

        var expected = ProfileRecipe.Build(e).ExpectedSketch!;
        Assert.Equal(16, expected.Curves); // two rounded squares: 4 lines + 4 arcs each
        Assert.Equal((4 * 38) + (2 * Math.PI * 6) + (4 * 38) + (2 * Math.PI * 3), expected.LengthMm, 6);
        Assert.Equal((2500 - ((4 - Math.PI) * 36)) - (1936 - ((4 - Math.PI) * 9)), expected.AreaMm2, 6);
    }

    [Fact]
    public void UniversalBeamMatchesPublishedValues()
    {
        var e = Evaluate("AU_UB", "200UB25.4");

        // Liberty: A = 3230 mm2, Ix = 23.6e6 mm4, Iy = 3.06e6 mm4
        Assert.InRange(e.AreaMm2, 3220, 3240);
        Assert.InRange(Number(Property(e, "Ix")), 23.4, 23.8);
        Assert.InRange(Number(Property(e, "Iy")), 3.03, 3.09);
        Assert.Equal("200UB25.4", e.Description);
    }

    [Fact]
    public void ChannelAndAngleHaveCentroidsAndPrincipalAxes()
    {
        var channel = Evaluate("AU_PFC", "100PFC");
        Assert.StartsWith("-", Property(channel, "Centroid"), StringComparison.Ordinal);
        Assert.StartsWith("-", Property(channel, "ShearCentre"), StringComparison.Ordinal);
        Assert.Equal(8 + 2, channel.PiercePoints.Count);

        var angle = Evaluate("AU_EA", "25 x 25 x 3");
        Assert.Equal("45.0 deg", Property(angle, "PrincipalAngle"));
        Assert.Equal("EA 25 x 25 x 3", angle.Description);
    }

    [Fact]
    public void EditedDimensionsMakeACustomProfile()
    {
        var e = Evaluate("AU_SHS", "50 x 50 x 3.0", ("t", 4), ("ri", 4), ("ro", 8));

        Assert.True(e.IsCustom);
        Assert.Equal("SHS 50 x 50 x 3.0 (CUSTOM)", e.Description);
        Assert.Equal("50x50x3.0_SHS_AS-NZS1163_CUSTOM", e.FileStem);
        Assert.Equal("Custom (based on AS/NZS 1163)", e.Standard);
    }

    [Fact]
    public void ATypedFileNameIsUsedAsItIs()
    {
        var e = ProfileEvaluator.Evaluate(new ProfileRequest("AU_SHS", "50 x 50 x 3.0", FileName: " frame tube "));
        Assert.Equal("frame tube", e.FileStem);
        Assert.Equal("50x50x3.0_SHS_AS-NZS1163", e.DefaultFileStem);

        var bad = ProfileEvaluator.Evaluate(new ProfileRequest("AU_SHS", "50 x 50 x 3.0", FileName: @"..\other"));
        Assert.False(bad.IsValid);
        Assert.DoesNotContain('\\', bad.FileStem);
    }

    [Fact]
    public void InsulationIsDrawnButNotStructural()
    {
        var type = ProfileCatalogue.Types.First(t => t.Shape == "DUCTR");
        var size = type.Sizes[0];
        var bare = Evaluate(type.Key, size.Label, ("ins", 0));
        var lagged = Evaluate(type.Key, size.Label, ("ins", 25));

        Assert.Equal(bare.AreaMm2, lagged.AreaMm2, 6);
        Assert.False(lagged.IsCustom);
        Assert.EndsWith(" + 25.0 mm insulation", lagged.Description, StringComparison.Ordinal);
        Assert.EndsWith("_INS25p0", lagged.FileStem, StringComparison.Ordinal);
        var sketch = ProfileRecipe.Build(lagged).ExpectedSketch!;
        Assert.True(sketch.ConstructionLengthMm > 0);
        Assert.True(sketch.AreaMm2 > ProfileRecipe.Build(bare).ExpectedSketch!.AreaMm2);
    }

    [Theory]
    [InlineData("AU_SHS", "50 x 50 x 3.0", "t", 30, "Wall is too thick for the section.")]
    [InlineData("AU_SHS", "50 x 50 x 3.0", "B", 0, "Width B must be more than 0.")]
    [InlineData("AU_SHS", "50 x 50 x 3.0", "ro", -1, "Outside corner radius can't be negative.")]
    [InlineData("AU_SHS", "50 x 50 x 3.0", "ro", 40, "A corner radius is too big for the edge it sits on - reduce it.")]
    [InlineData("AU_UB", "200UB25.4", "tf", 150, "Flanges are too thick for the depth.")]
    [InlineData("AU_UB", "200UB25.4", "tw", double.NaN, "Web thickness tw isn't a usable number.")]
    public void BadDimensionsAreRefused(string type, string size, string key, double value, string problem)
    {
        var e = Evaluate(type, size, (key, value));

        Assert.Equal(problem, Assert.Single(e.Problems));
        Assert.Throws<InvalidOperationException>(() => ProfileRecipe.Build(e));
    }

    [Theory]
    [InlineData("nope", "x", "Unknown profile type.")]
    [InlineData("AU_SHS", "nope", "Choose a size.")]
    public void UnknownChoicesAreRefused(string type, string size, string problem) =>
        Assert.Equal(problem, Assert.Single(Evaluate(type, size).Problems));

    [Theory]
    [InlineData(1234.4, "1234")]
    [InlineData(25.0, "25")]
    [InlineData(3.14159, "3.142")]
    [InlineData(0.0312345, "0.03123")]
    [InlineData(-12.3456, "-12.35")]
    public void NumbersShowFourSignificantFigures(double value, string shown) =>
        Assert.Equal(shown, ProfileEvaluator.Significant(value));
}
