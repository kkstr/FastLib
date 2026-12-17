using FastenerStudio.Core.Bearings.Catalogue;

namespace FastenerStudio.Core.Tests;

/// <summary>Made-up pages laid out as the catalogue lays them out. The figures are invented: none of SKF's
/// belong in this repository.</summary>
public class BearingCatalogueTests
{
    private const double Units = 501;

    private static List<PageWord> Line(double y, params (double X, string Text)[] words) =>
        [.. words.Select(w => new PageWord(w.Text, w.X, y))];

    /// <summary>A left page: d D B, one rating, mass, then two designation columns.</summary>
    private static List<PageWord> Left(string section, params (string?[] Cells, int Line)[] rows)
    {
        List<PageWord> words =
        [
            .. Line(758, (37, section), (56, "Test"), (80, "bearings")),
            .. Line(729, (3.7, section)), // the tab on the edge of the page
            .. Line(527, (38, "d"), (71, "D"), (104, "B"), (137, "C"), (420, "Bearing"), (450, "open")),
            // Units, with a blank word where a column has no unit of its own
            .. Line(Units, (38, "mm"), (71, " "), (104, " "), (137, "kN"), (365, "kg"), (418, "–"), (488, " ")),
        ];
        double[] x = [38, 71, 104, 137, 365, 418, 488];
        foreach (var (cells, line) in rows)
        {
            words.AddRange(cells.Select((c, i) => (c, i)).Where(c => c.c is not null)
                .Select(c => new PageWord(c.c!, x[c.i], 475 - (line * 17))));
        }

        return words;
    }

    /// <summary>The facing page: d, a shoulder and a snap ring groove diameter.</summary>
    private static List<PageWord> Right(params (string?[] Cells, int Line)[] rows)
    {
        List<PageWord> words =
        [
            .. Line(527, (38, "d"), (71, "d"), (104, "D")),
            .. Line(525, (76, "1"), (112, "3")),
            .. Line(Units, (38, "mm"), (71, " "), (104, " ")),
        ];
        double[] x = [38, 71, 104];
        foreach (var (cells, line) in rows)
        {
            words.AddRange(cells.Select((c, i) => (c, i)).Where(c => c.c is not null)
                .Select(c => new PageWord(c.c!, x[c.i], 475 - (line * 17))));
        }

        return words;
    }

    private static BearingCatalogue Read(params List<PageWord>[] pages) =>
        CatalogueReader.Read(pages.Length, n => pages[n - 1]);

    private static BearingCatalogue TwoPages() => Read(
        Left("1.3",
            (["10", "30", "9", "5,5", "0,05", "▶ 90-2Z", "90-Z"], 0),
            ([null, "35", "11", "8,1", "0,09", "91 NR", "–"], 1)),
        Right(
            (["10", "17", "28,5"], 0),
            ([null, "19", "33,5"], 1)));

    [Fact]
    public void ReadsColumnsAndSymbols()
    {
        var table = TableReader.Read(Right((["10", "17", "28,5"], 0)));

        Assert.NotNull(table);
        Assert.Equal(["d", "d1", "D3"], table.Columns.Select(c => c.Symbol));
        Assert.All(table.Columns, c => Assert.Equal("mm", c.Unit));
        Assert.Equal("17", Assert.Single(table.Rows).Cells[1]);
    }

    [Theory]
    [InlineData("0,54", 0.54)]
    [InlineData("130 000", 130000.0)]
    [InlineData("12", 12.0)]
    [InlineData("–", null)]
    [InlineData("M 6", null)]
    public void ReadsTheCataloguesNumbers(string text, double? value) => Assert.Equal(value, TableReader.Number(text));

    [Fact]
    public void JoinsFacingPagesLineForLine()
    {
        var table = Assert.Single(TwoPages().Tables);

        Assert.Equal("1.3", table.Section);
        Assert.Equal("Test bearings", table.Title);
        Assert.Equal(["d", "D", "B", "C", "", "", "", "d1", "D3"], table.Columns.Select(c => c.Symbol));
        Assert.Equal(2, table.Rows.Count);
        // The bore is printed once for the group
        Assert.Equal("10", table.Rows[1].Values[0]);
        Assert.Equal("33,5", table.Rows[1].Values[8]);
        Assert.Equal(["90-2Z", "90-Z"], table.Rows[0].Designations.Select(d => d.Name));
        Assert.True(table.Rows[0].Designations[0].Popular);
        Assert.Equal("91 NR", Assert.Single(table.Rows[1].Designations).Name);
    }

    [Fact]
    public void ABoreCarriesOnToTheNextPage()
    {
        var catalogue = Read(
            Left("1.1", (["10", "30", "9", "5,5", "0,05", "90", null], 0)),
            Left("1.1", (["cont.", "35", "11", "8,1", "0,09", "91", null], 0)));

        var table = Assert.Single(catalogue.Tables);
        Assert.Equal(["10", "10"], table.Rows.Select(r => r.Values[0]));
        Assert.Equal([1, 2], table.Rows.Select(r => r.Page));
    }

    [Fact]
    public void LeavesOutPagesThatAreNotBearings()
    {
        Assert.Empty(Read(Left("25.1", (["10", "30", "9", "5,5", "0,05", "KM 2", null], 0))).Tables);
        Assert.Null(CatalogueReader.Heading(Right((["10", "17", "28,5"], 0))));
    }

    [Fact]
    public void Searches()
    {
        var index = new CatalogueIndex(TwoPages());

        Assert.Equal(3, index.Count);
        Assert.Equal(3, index.Search(new CatalogueQuery(BoreMin: 10, BoreMax: 10)).Total);
        Assert.Equal("91 NR", Assert.Single(index.Search(new CatalogueQuery(OutsideMin: 31)).Items).Designation);
        Assert.Equal("91 NR", Assert.Single(index.Search(new CatalogueQuery(Text: "91nr")).Items).Designation);
        Assert.Equal("91 NR", Assert.Single(index.Search(new CatalogueQuery(SnapRingGroove: true)).Items).Designation);
        Assert.Equal("90-2Z", Assert.Single(index.Search(new CatalogueQuery(Closure: "shields")).Items).Designation);
        Assert.Equal("90-2Z", Assert.Single(index.Search(new CatalogueQuery(PopularOnly: true)).Items).Designation);
        Assert.Equal("91 NR", index.Search(new CatalogueQuery(Sort: "outside", Descending: true)).Items[0].Designation);
        Assert.Equal(0.05, index.Search(new CatalogueQuery(Text: "90-Z")).Items[0].Mass);

        var chapter = Assert.Single(index.Chapters());
        Assert.Equal(1, chapter.Number);
        Assert.Equal(3, Assert.Single(chapter.Styles).Count);
    }

    [Fact]
    public void DescribesOneBearing()
    {
        var index = new CatalogueIndex(TwoPages());
        var item = index.Search(new CatalogueQuery(Text: "90-2Z")).Items[0];

        var detail = index.Detail(item.Table, item.Row, item.Index);

        Assert.NotNull(detail);
        Assert.Equal("Test bearings", detail.Title);
        Assert.Equal("90-Z", Assert.Single(detail.SameLine).Designation);
        Assert.Equal("28,5", detail.Figures.Single(f => f.Symbol == "D3").Value);
        Assert.Equal("Snap ring groove diameter", detail.Figures.Single(f => f.Symbol == "D3").Label);
        Assert.Equal("Dynamic load rating", detail.Figures.Single(f => f.Symbol == "C").Label);
        Assert.Null(index.Detail(9, 0, 0));
    }

    [Theory]
    [InlineData("6204", "open")]
    [InlineData("6204-2Z", "shields")]
    [InlineData("6204-2RS1", "seals")]
    [InlineData("6204-2RSH/C3", "seals")]
    [InlineData("6204-Z", "one-side")]
    [InlineData("6204-ZNR", "one-side")]
    [InlineData("6204-RS1", "one-side")]
    [InlineData("6204 NR", "open")]
    public void TellsSealsFromShields(string designation, string closure) =>
        Assert.Equal(closure, CatalogueIndex.Closure(designation));

    [Fact]
    public void DropsTheInchLineUnderEachSize()
    {
        List<PageWord> page =
        [
            .. Line(758, (37, "8.2"), (56, "Test"), (80, "tapers")),
            .. Line(729, (3.7, "8.2")),
            .. Line(527, (38, "d"), (71, "D"), (104, "T")),
            .. Line(Units, (38, "mm/in."), (71, " "), (104, " "), (365, "kg"), (418, "–")),
            .. Line(475, (38, "25,4"), (71, "50"), (104, "14"), (365, "0,2"), (418, "T 1/2")),
            // "1.98" looks like a section number, but isn't at the edge of the page
            .. Line(466, (38, "1"), (71, "1.98"), (104, "0.56")),
            .. Line(458, (71, "57"), (104, "17"), (365, "0,3"), (418, "T 3/4")),
        ];

        var table = Assert.Single(Read(page).Tables);

        Assert.Equal(["25,4", "25,4"], table.Rows.Select(r => r.Values[0]));
    }

    [Fact]
    public void InchShaftsShareTheMillimetreLine()
    {
        List<PageWord> page =
        [
            .. Line(758, (37, "2.2"), (56, "Test"), (80, "inserts")),
            .. Line(527, (38, "d"), (71, "D"), (104, "B")),
            .. Line(Units, (38, "in"), (71, "mm"), (104, " "), (365, "kg"), (418, "–")),
            .. Line(475, (38, "1"), (71, "52"), (104, "30"), (365, "0,2"), (418, "YA 205-100")),
            .. Line(458, (38, "25,4"), (71, "52"), (104, "30"), (365, "0,2"), (418, "YB 205-100")),
            .. Line(441, (38, "1 3 /16"), (71, "62"), (104, "36"), (365, "0,3"), (418, "YA 206-103")),
        ];

        var table = Assert.Single(Read(page).Tables);

        Assert.Equal(["25,4", "25,4", "30,163"], table.Rows.Select(r => r.Values[0]));
    }

    [Theory]
    [InlineData("T", "B")] // a tapered bearing: overall width, inner ring width
    [InlineData("H", "B")] // double direction thrust: height, middle washer
    public void TheWidthIsTheOverallSize(string overall, string part)
    {
        CatalogueColumn Mm(string symbol) => new(symbol, "mm", "");
        var index = new CatalogueIndex(new BearingCatalogue([new CatalogueTable(
            "8.1", "Test bearings", [Mm("d"), Mm("D"), Mm(part), Mm(overall)],
            [new CatalogueRow(1, [new CatalogueDesignation("90", false, 0)], ["20", "50", "15", "16"])])]));

        Assert.Equal(16, index.Search(new CatalogueQuery()).Items[0].Width);
    }
}
