using System.Text.Json;
using FastenerStudio.Core.Bearings.Catalogue;

namespace FastenerStudio.Core.Tests;

/// <summary>Made-up tables: none of SKF's figures belong in this repository.</summary>
public class CatalogueCsvTests
{
    private static readonly BearingCatalogue Made = new(
    [
        new CatalogueTable("1.1", "Test bearings, \"made up\"",
            [new("d", "mm", "Bore"), new("", "–", "Bearing open\non both sides"), new("", "–", "Sealed")],
            [
                new CatalogueRow(12, [new("T 100", true, 1), new("T 100-2Z", false, 2)], ["11,5", "▶ T 100", "T 100-2Z"]),
                new CatalogueRow(13, [new("T 101", false, 1)], [null, "T 101", null]),
            ]),
        new CatalogueTable("5.1", "Other test bearings", [new("D", "mm", "Outside")], [new CatalogueRow(40, [new("T 9", false, 0)], ["T 9"])]),
    ]);

    private static string Written(BearingCatalogue catalogue)
    {
        using var writer = new StringWriter();
        CatalogueCsv.Write(catalogue, writer);
        return writer.ToString();
    }

    private static BearingCatalogue Parsed(string text) => CatalogueCsv.Read(new StringReader(text));

    [Fact]
    public void WhatIsWrittenReadsBackTheSame() =>
        Assert.Equal(JsonSerializer.Serialize(Made), JsonSerializer.Serialize(Parsed(Written(Made))));

    [Fact]
    public void ASpreadsheetsSpareCommasAndLinesAreIgnored()
    {
        // What saving from a spreadsheet does: every line as wide as the widest, and empty ones after
        var saved = Written(Made).Replace("\r\n", ",,\n", StringComparison.Ordinal)
            .Replace("open,,\non", "open\non", StringComparison.Ordinal) + ",,,,,\n";

        Assert.Equal(JsonSerializer.Serialize(Made), JsonSerializer.Serialize(Parsed(saved)));
    }

    [Theory]
    [InlineData("designation,d,D\r\nT 100,11,22\r\n")]
    [InlineData("table,1.1,Test,2\r\nsymbol,,d\r\n")]
    [InlineData("table,1.1,Test,1\r\nsymbol,,d\r\nunit,,mm\r\nheading,,Bore\r\n12,9:T 100,11\r\n")]
    [InlineData("table,1.1,\"Test,1\r\n")]
    public void AnythingElseIsRefused(string text) => Assert.Throws<FormatException>(() => Parsed(text));
}
