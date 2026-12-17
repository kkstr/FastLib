using FastenerStudio.Core.Bearings.Catalogue;
using FastenerStudio.Core.Cad;

namespace FastenerStudio.Core.Tests;

/// <summary>The figures here are made up.</summary>
public class BearingIdentifierTests
{
    private static readonly BearingIdentifier Finder = new(new CatalogueIndex(new BearingCatalogue(
    [
        Table("1.1", ("7001", "20", "50", "16"), ("7001-2RS1", "20", "50", "16"), ("NU 7001 ECP", "30", "60", "18")),
        Table("9.3", ("7001", "18", "50", "16")),
    ])));

    private static CatalogueTable Table(string section, params (string Name, string D, string Outside, string B)[] rows) =>
        new(section, "Test bearings", [new("d", "mm", ""), new("D", "mm", ""), new("B", "mm", "")],
            [.. rows.Select(r => new CatalogueRow(1, [new CatalogueDesignation(r.Name, false, 0)], [r.D, r.Outside, r.B]))]);

    private static ScannedComponent Part(
        string file, RoundSize? size = null, string? designation = null, string? supplier = null, params ScannedComponent[] children)
    {
        var properties = new Dictionary<string, string>();
        if (designation is not null)
        {
            properties["Designation"] = designation;
        }

        if (supplier is not null)
        {
            properties["Supplier"] = supplier;
        }

        return new(file + "-1", file, properties, size, children);
    }

    private static IReadOnlyList<FoundBearing> Find(params ScannedComponent[] parts) =>
        Finder.Identify(new AssemblyScan("Test", parts, [])).Bearings;

    private static readonly RoundSize Size = new(20, 50, 16);

    [Fact]
    public void PropertiesSayWhatItIs()
    {
        var found = Assert.Single(Find(Part("anything", designation: "7001-2RS1", supplier: "SKF")));

        Assert.Equal(("Properties", true, "7001-2RS1"), (found.FoundBy, found.Certain, found.Candidates[0].Designation));
        // Another supplier's designation is not SKF's
        Assert.Empty(Find(Part("anything", designation: "7001", supplier: "NSK")));
    }

    [Theory]
    [InlineData("SKF_7001-2RS1", "7001-2RS1")]
    [InlineData("7001 2RS bearing", "7001-2RS1")]
    [InlineData("SKF_NU_7001_ECP", "NU 7001 ECP")]
    public void ANameIsCheckedAgainstTheSize(string file, string designation)
    {
        var size = designation.StartsWith("NU", StringComparison.Ordinal) ? new RoundSize(30, 60, 18) : Size;
        var found = Assert.Single(Find(Part(file, size)));

        Assert.Equal(("Name and size", true, designation), (found.FoundBy, found.Certain, found.Candidates[0].Designation));
    }

    [Fact]
    public void ANumberInANameThatDoesntFitIsNotABearingUnlessItSaysSo()
    {
        Assert.Empty(Find(Part("bracket 7001", new RoundSize(5, 12, 4))));

        var flagged = Assert.Single(Find(Part("SKF 7001", new RoundSize(5, 12, 4))));
        Assert.False(flagged.Certain);
        Assert.NotNull(flagged.Note);
    }

    [Fact]
    public void SizeAloneIsOnlyPossible()
    {
        var found = Assert.Single(Find(Part("part42", Size)));

        Assert.Equal(("Size only", false), (found.FoundBy, found.Certain));
        Assert.Equal(["7001", "7001-2RS1"], found.Candidates.Select(c => c.Designation));
        // The bearing on its own, not the one listed with a sleeve
        Assert.Equal("1.1", found.Candidates[0].Section);
        Assert.Empty(Find(Part("part42", new RoundSize(20, 50, 16.2))));
    }

    private static readonly BearingIdentifier NskFinder = new(new CatalogueIndex(new BearingCatalogue(
    [
        Table("1.1", ("7001", "20", "50", "16"), ("7001DDU", "20", "50", "16"), ("7001VV", "20", "50", "16"),
            ("7001ZZ", "20", "50", "16"), ("60/22", "22", "44", "12"), ("6022", "110", "170", "28")),
    ]), "NSK"));

    private static FoundBearing FindNsk(ScannedComponent part) =>
        Assert.Single(NskFinder.Identify(new AssemblyScan("Test", [part], [])).Bearings);

    [Fact]
    public void EachSupplierTakesItsOwnProperties()
    {
        var found = FindNsk(Part("anything", designation: "7001DDU", supplier: "NSK"));

        Assert.Equal(("Properties", true, "7001DDU"), (found.FoundBy, found.Certain, found.Candidates[0].Designation));
        Assert.Empty(NskFinder.Identify(new AssemblyScan("Test", [Part("anything", designation: "7001", supplier: "SKF")], [])).Bearings);
    }

    [Theory]
    [InlineData("NSK_7001DDU", "7001DDU")]
    [InlineData("SKF_7001-2RS1", "7001DDU")]
    [InlineData("7001-2Z", "7001ZZ")]
    [InlineData("7001 2RZ", "7001VV")]
    public void NskFindsItsOwnNameForABearing(string file, string designation)
    {
        var found = FindNsk(Part(file, Size));

        Assert.Equal(("Name and size", true, designation), (found.FoundBy, found.Certain, found.Candidates[0].Designation));
    }

    [Theory]
    [InlineData("NSK_7001DDU", "7001-2RS1")]
    [InlineData("NSK_7001ZZ", "7001")] // no shielded one here
    public void SkfFindsItsOwnNameForAnNskBearing(string file, string designation) =>
        Assert.Equal(designation, Assert.Single(Find(Part(file, Size))).Candidates[0].Designation);

    [Fact]
    public void ASealSkfListsUnderAnotherSuffixIsStillSealed()
    {
        var finder = new BearingIdentifier(new CatalogueIndex(new BearingCatalogue(
            [Table("1.1", ("7001", "20", "50", "16"), ("7001-2RSH", "20", "50", "16"))])));

        var found = Assert.Single(finder.Identify(new AssemblyScan("Test", [Part("SKF_7001-2RS1", Size, "7001-2RS1", "SKF")], [])).Bearings);

        Assert.Equal(("Properties", "7001-2RSH"), (found.FoundBy, found.Candidates[0].Designation));
    }

    [Fact]
    public void AnotherSuppliersPartSaysSo()
    {
        var found = FindNsk(Part("SKF_7001", Size, designation: "7001", supplier: "SKF"));

        Assert.Contains("SKF", found.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void ASlashInTheDesignationCounts()
    {
        Assert.Equal("60/22", FindNsk(Part("anything", designation: "60/22")).Candidates[0].Designation);
        Assert.Equal("6022", FindNsk(Part("anything", designation: "6022")).Candidates[0].Designation);
    }

    [Fact]
    public void LooksInsideAssembliesAndCountsRepeats()
    {
        var bearing = Part("7001-2RS1", Size);
        var found = Find(
            Part("gearbox", children: [bearing, Part("shaft")]),
            Part("idler", Size, children: [bearing]));

        var group = Assert.Single(found);
        Assert.Equal(2, group.Instances.Count);
    }

    [Fact]
    public void ABearingMadeOfSeveralPartsIsFoundByItsSize()
    {
        var found = Assert.Single(Find(Part("import", Size, children: [Part("ring a"), Part("ring b")])));

        Assert.Equal("import", found.File);
    }
}
