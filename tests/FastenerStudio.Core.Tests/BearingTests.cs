using System.Text;
using System.Text.RegularExpressions;
using FastenerStudio.Core.Bearings;
using FastenerStudio.Core.Preview;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

public class BearingTests
{
    private static BearingRequest Deep6204(string supplier = "skf", string closure = "open") =>
        new(supplier, "deep-groove", "62", 4, closure);

    private static PartRecipe Recipe(BearingRequest request) => BearingRecipe.Build(BearingEvaluator.Evaluate(request));

    [Fact]
    public void SizeTablesAreTheMacros()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "FastenerStudio.sln")))
        {
            folder = folder.Parent!;
        }

        var macro = File.ReadAllText(Path.Combine(folder.FullName, "reference", "vba", "BearingGenerator.bas"), Encoding.Latin1);
        string Table(string name) => Regex.Match(macro, $"Const {name} As String = \"([^\"]*)\"").Groups[1].Value;

        var checkedSizes = 0;
        foreach (var type in BearingData.Types)
        {
            foreach (var series in type.Series)
            {
                // 72xx B and NU 2xx use the dimension series of 62xx, 73xx and NU 3xx that of 63xx.
                var (table, width) = series.Key switch
                {
                    "72" or "2" => ("S62", "B"),
                    "73" or "3" => ("S63", "B"),
                    "511" or "512" => ("S" + series.Key, "T"),
                    var k => ("S" + k, "B"),
                };
                var d = Table(table + "_D").Split(' ');
                var b = Table(table + "_" + width).Split(' ');
                var r = Table(table + "_R").Split(' ');
                Assert.Equal(21, d.Length);
                var firstCode = series.Key == "2" ? 2 : series.Key == "3" ? 3 : 0;
                Assert.Equal(Enumerable.Range(firstCode, 21 - firstCode).Where(c => d[c] != "-"), series.Sizes.Select(s => s.BoreCode));
                foreach (var size in series.Sizes)
                {
                    Assert.Equal(FormattableString.Invariant($"{size.Outside} {size.Width} {size.CornerRadius}"),
                        $"{d[size.BoreCode]} {b[size.BoreCode]} {r[size.BoreCode]}");
                    checkedSizes++;
                }
            }
        }

        Assert.Equal(63 + 42 + 37 + 40, checkedSizes); // deep groove, angular, NU, thrust
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 12)]
    [InlineData(2, 15)]
    [InlineData(3, 17)]
    [InlineData(4, 20)]
    [InlineData(20, 100)]
    public void BoreComesFromTheBoreCode(int code, double bore)
    {
        Assert.Equal(bore, BearingData.BoreFor(code));
    }

    [Theory]
    [InlineData("skf", "deep-groove", "62", 4, "open", "6204", "SKF_6204_SIMPLE")]
    [InlineData("skf", "deep-groove", "62", 4, "shields", "6204-2Z", "SKF_6204-2Z_SIMPLE")]
    [InlineData("skf", "deep-groove", "60", 0, "seals", "6000-2RS1", "SKF_6000-2RS1_SIMPLE")]
    [InlineData("nsk", "deep-groove", "62", 4, "shields", "6204ZZ", "NSK_6204ZZ_SIMPLE")]
    [InlineData("nsk", "deep-groove", "62", 4, "seals", "6204DDU", "NSK_6204DDU_SIMPLE")]
    [InlineData("nsk", "deep-groove", "63", 20, "noncontact", "6320VV", "NSK_6320VV_SIMPLE")]
    [InlineData("skf", "angular-contact", "72", 4, "open", "7204 B", "SKF_7204-B_SIMPLE")]
    [InlineData("nsk", "angular-contact", "73", 4, "open", "7304B", "NSK_7304B_SIMPLE")]
    [InlineData("skf", "cylindrical-nu", "2", 4, "open", "NU 204", "SKF_NU204_SIMPLE")]
    [InlineData("nsk", "cylindrical-nu", "3", 3, "open", "NU303", "NSK_NU303_SIMPLE")]
    [InlineData("skf", "thrust", "511", 4, "open", "51104", "SKF_51104_SIMPLE")]
    [InlineData("nsk", "thrust", "512", 20, "open", "51220", "NSK_51220_SIMPLE")]
    public void DesignationsFollowTheSupplier(string supplier, string type, string series, int code, string closure,
        string designation, string stem)
    {
        var e = BearingEvaluator.Evaluate(new(supplier, type, series, code, closure));

        Assert.Empty(e.Problems);
        Assert.Equal(designation, e.Designation);
        Assert.Equal(stem, e.FileStem);
    }

    [Fact]
    public void NamesAndPropertiesAreTheMacrosPlusTheSupplier()
    {
        var e = BearingEvaluator.Evaluate(Deep6204(closure: "shields"));

        Assert.Equal("DEEP GROOVE BALL BEARING 6204-2Z 20x47x14 (SIMPLIFIED)", e.Description);
        Assert.Equal("Alloy Steel", e.Material);
        Assert.Equal("ISO 15", e.Properties["Standard"]);
        Assert.Equal("SKF", e.Properties["Supplier"]);
        Assert.Equal("20.0", e.Properties["Bore"]);
        Assert.Equal("47.0", e.Properties["OutsideDiameter"]);
        Assert.Equal("14.0", e.Properties["Width"]);
        Assert.Equal("1.0", e.Properties["CornerRadius"]);
        Assert.Equal("Normal (ISO 492)", e.Properties["Tolerance"]);
        Assert.Equal("2Z (shields)", e.Properties["Seals"]);
        Assert.Equal("Simplified envelope", e.Properties["Model"]);
        Assert.Equal("SKF_6204-2Z_SIMPLE", e.Properties["PartNo"]);
    }

    [Fact]
    public void ThrustBearingsHaveAHeightAndNoSeals()
    {
        var e = BearingEvaluator.Evaluate(new("skf", "thrust", "511", 4));

        Assert.Equal("10.0", e.Properties["Height"]);
        Assert.False(e.Properties.ContainsKey("Width"));
        Assert.False(e.Properties.ContainsKey("Seals"));
        Assert.Equal("ISO 104", e.Standard);
        Assert.Equal("Normal (ISO 199)", e.Properties["Tolerance"]);
    }

    [Fact]
    public void ChangedDimensionsMakeItCustom()
    {
        var e = BearingEvaluator.Evaluate(Deep6204() with { Dimensions = new Dictionary<string, double> { ["B"] = 12 } });

        Assert.True(e.IsCustom);
        Assert.Equal("SKF_6204_SIMPLE_CUSTOM", e.FileStem);
        Assert.EndsWith("20x47x12 (SIMPLIFIED) (CUSTOM)", e.Description, StringComparison.Ordinal);
        Assert.Equal("Custom (based on ISO 15)", e.Properties["Standard"]);
    }

    [Theory]
    [InlineData("d", 0, "Enter a bore.")]
    [InlineData("D", 21, "Outside diameter")]
    [InlineData("B", 0, "width / height")]
    [InlineData("r", -1, "negative")]
    [InlineData("r", 3.5, "too big")]
    public void ImpossibleDimensionsAreRefused(string key, double value, string problem)
    {
        var e = BearingEvaluator.Evaluate(Deep6204() with { Dimensions = new Dictionary<string, double> { [key] = value } });

        Assert.Contains(problem, Assert.Single(e.Problems), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("skf", "cylindrical-nu", "2", 1, "open")] // NU 2xx starts at bore code 02
    [InlineData("skf", "thrust", "511", 19, "open")] // no 51119
    [InlineData("skf", "deep-groove", "62", 4, "noncontact")] // VV is NSK
    [InlineData("nsk", "thrust", "511", 4, "seals")]
    [InlineData("fag", "deep-groove", "62", 4, "open")]
    public void UnavailableCombinationsAreRefused(string supplier, string type, string series, int code, string closure)
    {
        Assert.False(BearingEvaluator.Evaluate(new(supplier, type, series, code, closure)).IsValid);
    }

    [Fact]
    public void TheEnvelopeIsARoundedRingAboutY()
    {
        var recipe = Recipe(Deep6204());

        Assert.Empty(recipe.Validate());
        Assert.Equal(PartAxis.Y, recipe.Axis);
        Assert.Equal("Alloy Steel", recipe.Material);
        Assert.Equal(new Box3(-23.5, -7, -23.5, 23.5, 7, 23.5), recipe.Expected!.BoundsMm);
        Assert.Equal(EnvelopeVolume(ri: 10, ro: 23.5, width: 14, r: 1), recipe.Expected.VolumeMm3!.Value, 2);
    }

    [Fact]
    public void EveryStandardSizeOfBothSuppliersBuilds()
    {
        var count = 0;
        foreach (var supplier in BearingSupplier.All)
        {
            foreach (var type in BearingData.Types)
            {
                foreach (var series in type.Series)
                {
                    foreach (var size in series.Sizes)
                    {
                        var recipe = Recipe(new(supplier.Id, type.Id, series.Key, size.BoreCode));
                        Assert.Empty(recipe.Validate());
                        var expected = EnvelopeVolume(size.Bore / 2, size.Outside / 2, size.Width, size.CornerRadius);
                        Assert.InRange(recipe.Expected!.VolumeMm3!.Value, expected * (1 - 1e-6), expected * (1 + 1e-6));
                        count++;
                    }
                }
            }
        }

        Assert.Equal(2 * 182, count);
    }

    [Fact]
    public void MateReferencesAreBoreThenHousing()
    {
        var mates = Recipe(Deep6204()).Operations.OfType<MateReference>().ToList();

        Assert.Equal(["Shaft", "Housing"], mates.Select(m => m.Name));
        Assert.Equal([10d, 23.5], mates.Select(m => m.CylinderRadiusMm));
        Assert.All(mates, m => Assert.True(m.CylinderFirst));
        Assert.All(mates, m => Assert.Equal(-7, m.SeatingFaceZ));
        Assert.All(mates, m => Assert.Equal(MateAlignment.AntiAligned, m.SeatingAlignment));
    }

    [Fact]
    public void PreviewLiesAlongY()
    {
        var mesh = RecipeMesher.FromRecipe(Recipe(Deep6204()));

        Assert.False(mesh.Approximate);
        var vertices = Enumerable.Range(0, mesh.Positions.Length / 3)
            .Select(i => (X: mesh.Positions[3 * i], Y: mesh.Positions[(3 * i) + 1], Z: mesh.Positions[(3 * i) + 2]))
            .ToList();
        Assert.Equal(7, vertices.Max(v => v.Y), 3);
        Assert.Equal(23.5, vertices.Max(v => v.X), 3);
        Assert.Equal(23.5, vertices.Max(v => v.Z), 3);
    }

    [Fact]
    public void CatalogueFiguresAreWrittenToTheStandardPartOnly()
    {
        var catalogue = SupplierCatalogue.Parse(
            "designation,order_code,C_kN,C0_kN,reference_rpm,limiting_rpm,mass_kg\r\nNU 204,NU 204 ECP,11.5,6.2,\"12,000\",,0.11\r\n");

        var e = BearingEvaluator.Evaluate(new("skf", "cylindrical-nu", "2", 4), catalogue);
        var custom = BearingEvaluator.Evaluate(
            new("skf", "cylindrical-nu", "2", 4, Dimensions: new Dictionary<string, double> { ["B"] = 13 }), catalogue);

        Assert.Empty(catalogue.Problems);
        Assert.Equal("NU 204 ECP", e.Properties["OrderCode"]);
        Assert.Equal("11.5", e.Properties["DynamicLoadRating_kN"]);
        Assert.Equal("6.2", e.Properties["StaticLoadRating_kN"]);
        Assert.Equal("12000", e.Properties["ReferenceSpeed_rpm"]);
        Assert.False(e.Properties.ContainsKey("LimitingSpeed_rpm"));
        Assert.Equal("0.11", e.Properties["CatalogueMass_kg"]);
        Assert.False(custom.Properties.ContainsKey("DynamicLoadRating_kN"));
        Assert.Null(custom.Rating);
    }

    [Fact]
    public void TypingMistakesInTheFileAreReportedNotUsed()
    {
        var catalogue = SupplierCatalogue.Parse("designation;C_kN;mass_kg\n6204;12,7;0.1\n6205;abc;\n6204;13;\n;5;\n");

        Assert.Equal(1, catalogue.Count);
        Assert.Null(catalogue.Find("6204")!.DynamicKn); // not 127
        Assert.Equal(3, catalogue.Problems.Count);
    }

    [Fact]
    public void AFileWithoutADesignationColumnSaysSo()
    {
        Assert.Contains("designation", Assert.Single(SupplierCatalogue.Parse("a,b\n1,2\n").Problems), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("skf", 3)]
    [InlineData("nsk", 4)]
    public void TheTemplateListsEveryDesignationAndHoldsNoFigures(string supplierId, int closures)
    {
        var supplier = BearingSupplier.Find(supplierId)!;

        var text = SupplierCatalogue.Template(supplier);
        var rows = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.StartsWith("designation,order_code,", rows[0], StringComparison.Ordinal);
        Assert.Equal(1 + (63 * closures) + 42 + 37 + 40, rows.Length);
        Assert.Equal(rows.Length - 1, rows.Skip(1).Select(r => r.Split(',')[0]).Distinct().Count());
        Assert.Equal(0, SupplierCatalogue.Parse(text).Count);
        Assert.Empty(SupplierCatalogue.Parse(text).Problems);
    }

    [Fact]
    public void ABatchIsEverySizeOfASeriesOrOfTheType()
    {
        var series = BearingBatchPlanner.Plan(new("nsk", "deep-groove", "62", "shields"));
        var type = BearingBatchPlanner.Plan(new("skf", "thrust"));

        Assert.Equal(21, series.Count);
        Assert.Equal("NSK_6200ZZ_SIMPLE.SLDPRT", series[0].FileName);
        Assert.All(series, i => Assert.True(i.IsValid));
        Assert.Equal(40, type.Count);
        Assert.Equal(PartAxis.Y, type[0].CreateRecipe().Axis);
    }

    /// <summary>A rectangle ring less the four corner offcuts, each by Pappus: area (1 - pi/4)r², centred
    /// r(10 - 3 pi) / (12 - 3 pi) in from both flat sides.</summary>
    private static double EnvelopeVolume(double ri, double ro, double width, double r)
    {
        var plain = Math.PI * ((ro * ro) - (ri * ri)) * width;
        var area = (1 - (Math.PI / 4)) * r * r;
        var inset = r * (10 - (3 * Math.PI)) / (12 - (3 * Math.PI));
        var corners = 2 * area * 2 * Math.PI * ((ri + inset) + (ro - inset));
        return plain - corners;
    }
}
