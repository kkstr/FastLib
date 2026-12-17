using System.Globalization;
using FastenerStudio.Core.Bearings;
using FastenerStudio.Core.Bearings.Catalogue;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

/// <summary>The pages and figures here are made up: only the order of the columns is NSK's.</summary>
public class NskCatalogueTests
{
    private const double Step = 28;
    private const double Cell = 20;

    private static double At(int column) => 50 + (column * Step);

    /// <summary>A page as the program hands it over: a heading, the last word of the column headings, and lines
    /// of cells, each in its column. An empty text is no cell.</summary>
    private static List<TextCell> Page(string heading, params string[][] lines)
    {
        List<TextCell> cells = [new("■" + heading, 40, 300, 600), new("approx.", 700, 730, 400)];
        for (var l = 0; l < lines.Length; l++)
        {
            for (var c = 0; c < lines[l].Length; c++)
            {
                if (lines[l][c].Length > 0)
                {
                    cells.Add(new TextCell(lines[l][c], At(c), At(c) + Cell, 380 - (10 * l)));
                }
            }
        }

        return cells;
    }

    // Deep groove, the largest sizes: d D B r C C0 f0, two speeds, name, da, Da, ra, mass
    private static string[] Open(string bore, string name) =>
        [bore, "900", "90", "3", "120 000", "98 500", "15", "2 000", "2 400", name, "400", "800", "2.5", "12.5"];

    private static CatalogueTable Read(List<TextCell> cells)
    {
        var page = NskReader.Read(7, cells);
        Assert.Null(page.Problem);
        return Assert.Single(page.Tables);
    }

    private static string? Value(CatalogueTable table, CatalogueRow row, string symbol, string unit = "") =>
        row.Values[table.Columns.ToList().FindIndex(c => c.Symbol == symbol && (unit.Length == 0 || c.Unit == unit))];

    [Fact]
    public void APageIsReadWithItsLoadsInKilonewtons()
    {
        var table = Read(Page("SINGLE-ROW DEEP GROOVE BALL BEARINGS", Open("500", "99/500"), Open("", "90/500")));

        Assert.Equal("1.1", table.Section);
        Assert.Equal(["99/500", "90/500"], table.Rows.Select(r => r.Designations.Single().Name));
        Assert.All(table.Rows, r => Assert.Equal(7, r.Page));
        // The bore printed once serves the lines under it
        Assert.Equal("500", Value(table, table.Rows[1], "d"));
        Assert.Equal("120", Value(table, table.Rows[0], "C", "kN"));
        Assert.Equal("98.5", Value(table, table.Rows[0], "C0"));
        Assert.Equal("12.5", Value(table, table.Rows[0], "m"));
    }

    [Fact]
    public void APageWhoseColumnsDontCountIsLeftOutNotGuessed()
    {
        var short1 = Open("500", "99/500")[..13];

        var page = NskReader.Read(7, Page("SINGLE-ROW DEEP GROOVE BALL BEARINGS", short1, short1));

        Assert.Empty(page.Tables);
        Assert.Contains("13 columns", page.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void ANameIsTheSameWithOrWithoutItsSpace()
    {
        var index = new CatalogueIndex(new BearingCatalogue(
        [
            new("3.1", "Test", [new("d", "mm", ""), new("D", "mm", ""), new("B", "mm", "")],
                [new CatalogueRow(1, [new CatalogueDesignation("7001 B", false, 0)], ["20", "50", "16"])]),
        ]), "NSK");

        Assert.Equal("7001 B", index.Named("7001B", 20, 50, 16)?.Bearing.Designation);
        Assert.Null(index.Named("7001C", 20, 50, 16));
    }

    [Fact]
    public void APageThatIsNoTableIsPassedOver()
    {
        Assert.Null(NskReader.Read(1, [new TextCell("Introduction", 40, 100, 600)]).Problem);
        Assert.Empty(NskReader.Read(1, [new TextCell("■SPHERICAL ROLLER BEARINGS", 40, 300, 600)]).Tables);
    }

    [Fact]
    public void TheRingArrangementsRunTogetherAreToldApart()
    {
        // d D B r r1 F E C C0, four speeds, name, cage twice, NU NJ NUP N NF, eight shoulders, ra rb, mass
        string[] Line(string name, params string[] marks) =>
            ["20", "47", "14", "1", "0.6", "27", "—", "25 000", "22 000", "9 000", "—", "12 000", "14 000", name, "W", "—",
                .. marks, "25", "24", "26", "30", "33", "42", "43", "41", "1", "0.6", "0.1"];
        var apart = Page("SINGLE-ROW CYLINDRICAL ROLLER BEARINGS",
            Line("NU999", "—", "—", "—", "—", "—"), Line("NU998", "—", "—", "—", "—", "—"));
        // A line where the first three marks came as one cell
        var together = Page("SINGLE-ROW CYLINDRICAL ROLLER BEARINGS", [], [], Line("NU997", "", "", "", "—", "—"));
        together.Add(new TextCell("NU NJ NUP", At(16), At(18) + Cell, 360));

        var table = Read([.. apart, .. together.Skip(2)]);

        Assert.Equal(["NU997", "NJ997", "NUP997"], table.Rows[2].Designations.Select(d => d.Name));
    }

    // Extra small: d D B B1 r r1 C C0, two speeds, open and shielded names, suffix, VV, DD, six shoulders, two masses
    private static string[] Small(string open, string shielded, string suffix, string vv, string dd) =>
        ["5", "11", "3", "5", "0.15", "0.1", "700", "250", "40 000", "50 000", open, shielded, suffix, vv, dd,
            "6.2", "6.0", "9.8", "9.9", "0.15", "0.1", "1.2", "1.9"];

    [Fact]
    public void AShieldedBearingsOwnWidthAndMassMakeARowOfItsOwn()
    {
        var table = Read(Page("EXTRA SMALL BALL BEARINGS", Small("999", "999", "ZZ1", "VV", "DD"), Small("—", "MR 998", "ZZ", "VV", "—")));

        Assert.Equal("1.7", table.Section);
        Assert.Equal(3, table.Rows.Count);
        var (open, closed, onlyClosed) = (table.Rows[0], table.Rows[1], table.Rows[2]);
        Assert.Equal(["999"], open.Designations.Select(d => d.Name));
        Assert.Equal(["999 ZZ1", "999 VV", "999 DD"], closed.Designations.Select(d => d.Name));
        // No open bearing: the sealed kinds take the shielded one's number
        Assert.Equal(["MR 998 ZZ", "MR 998 VV"], onlyClosed.Designations.Select(d => d.Name));
        Assert.Equal(("3", "0.15", "0.0012"), (Value(table, open, "B"), Value(table, open, "r1,2 min"), Value(table, open, "m")));
        Assert.Equal(("5", "0.1", "0.0019"), (Value(table, closed, "B"), Value(table, closed, "r1,2 min"), Value(table, closed, "m")));
        Assert.Equal("0.7", Value(table, open, "C", "kN"));
    }

    private static CatalogueIndex Nsk(params string[] names)
    {
        CatalogueColumn[] columns =
        [
            new("d", "mm", "d"), new("D", "mm", "D"), new("B", "mm", "B"), new("C", "kN", "Dynamic load rating"),
            new("n", "r/min", "Limiting speed, grease"), new("n", "r/min", "Limiting speed, DU and DDU seals"),
            new("n", "r/min", "Limiting speed, oil"), new("Designation", "", "Designation"),
        ];
        var rows = names.Select(n => new CatalogueRow(9, [new(n, false, 7)], ["20", "47", "14", "12.8", "17000", "9000", "20000", null]));
        return new CatalogueIndex(new BearingCatalogue([new CatalogueTable("1.1", "Made-up bearings", columns, [.. rows])]), "NSK");
    }

    [Theory]
    [InlineData("999", "open", false, 17000)]
    [InlineData("999ZZ", "shields", false, 17000)]
    [InlineData("999VV", "seals", false, 17000)]
    [InlineData("999DDU", "seals", false, 9000)]
    [InlineData("999N", "open", true, 17000)]
    [InlineData("999NR", "open", true, 17000)]
    public void NsksSuffixesSayWhatABearingIs(string name, string closure, bool groove, double speed)
    {
        var found = Assert.Single(Nsk(name).Items);

        Assert.Equal((closure, groove, speed), (found.Closure, found.Groove, found.Speed));
    }

    [Fact]
    public void AnNskBearingIsNamedAsNsksAndSoAreItsSpeeds()
    {
        var detail = Nsk("999ZZ").Detail(0, 0, 0)!;

        var model = CatalogueShape.Build(detail)!;

        Assert.Equal("NSK", detail.Supplier);
        Assert.Contains(detail.Figures, f => f.Label == "Limiting speed, oil" && f.Value == "20000");
        Assert.Equal("NSK_999ZZ", model.Recipe.FileStem);
        Assert.Equal("NSK", model.Recipe.Properties["Supplier"]);
        Assert.StartsWith("NSK 999ZZ ", model.Recipe.Properties["Description"], StringComparison.Ordinal);
    }

    [Fact]
    public void AFlangeIsPartOfTheOuterRingAndSeatsTheHousing()
    {
        CatalogueModel Build(params (string Symbol, string Value)[] flange) => CatalogueShape.Build(new CatalogueDetail(
            new CatalogueItem(0, 0, 0, "F 999", false, "1.8", 5, 16, 5, null, null, null, null, "open", false),
            "Made-up bearings", 1,
            [.. flange.Select(f => new CatalogueFigure(f.Symbol, f.Symbol, "mm", f.Value))], [], "NSK"))!;
        double Volume(CatalogueModel m) => m.Recipe.Expected!.VolumeMm3!.Value;

        var (plain, flanged) = (Build(), Build(("Df", "18"), ("Cf", "1")));

        Assert.Empty(flanged.Recipe.Validate());
        Assert.Equal(9, flanged.Recipe.Expected!.BoundsMm.MaxX, 6);
        // A washer 1 mm thick from 16 to 18 across
        Assert.Equal(Volume(plain) + (Math.PI * ((9 * 9) - (8 * 8))), Volume(flanged), 3);
        var housing = flanged.Recipe.Operations.OfType<MateReference>().Single(m => m.Name == "Housing");
        Assert.Equal(-1.5, housing.SeatingFaceZ);
    }

    [Fact]
    public void ATaperedBearingWithNoRibDiameterIsStillShaped()
    {
        var detail = new CatalogueDetail(
            new CatalogueItem(0, 0, 0, "HR 999 J", false, "8.1", 25, 52, 16.25, null, null, null, null, "open", false),
            "Made-up bearings", 1,
            [new("B", "B", "mm", "15"), new("C", "C", "mm", "13"), new("e", "e", "–", "0.37")], [], "NSK");

        var model = CatalogueShape.Build(detail)!;

        Assert.False(model.Envelope);
        Assert.Equal(2, model.Recipe.Expected!.Bodies);
    }

    [Fact]
    public void AStandardListsBearingSaysWhoseItIs() =>
        Assert.Equal("NSK", new StandardList("nsk").Find(0, 0, 0)!.Value.Detail.Supplier);

    [Fact]
    public void TheCatalogueCsvKeepsAPagesTables()
    {
        var read = NskReader.Gather([Read(Page("SINGLE-ROW DEEP GROOVE BALL BEARINGS", Open("500", "99/500"), Open("", "90/500")))]);
        using var file = new StringWriter(CultureInfo.InvariantCulture);
        CatalogueCsv.Write(read, file);

        var again = CatalogueCsv.Read(new StringReader(file.ToString()));

        Assert.Equal(2, again.Count());
    }
}
