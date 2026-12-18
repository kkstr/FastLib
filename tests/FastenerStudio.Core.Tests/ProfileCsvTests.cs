using FastenerStudio.Core.Profiles;

namespace FastenerStudio.Core.Tests;

public class ProfileCsvTests
{
    private static readonly IReadOnlyList<ProfileType> Built = ProfileCatalogue.BuiltIn;

    private static ProfileType Type(IReadOnlyList<ProfileType> types, string key) => types.First(t => t.Key == key);

    [Fact]
    public void TheWholeCatalogueExportedAndLoadedAgainChangesNothing()
    {
        var csv = ProfileCsv.Export(Built);
        var (types, report) = ProfileCsv.Apply(csv, Built);

        Assert.Equal(0, report.Added);
        Assert.Equal(0, report.NewTypes);
        Assert.Equal(0, report.Skipped);
        Assert.Equal(Built.Sum(t => t.Sizes.Count), report.Changed);
        Assert.Equal(Built.Count, types.Count);
        for (var i = 0; i < Built.Count; i++)
        {
            Assert.Equal(Built[i].Key, types[i].Key);
            Assert.Equal(Built[i].Sizes.Count, types[i].Sizes.Count);
            for (var s = 0; s < Built[i].Sizes.Count; s++)
            {
                Assert.Equal(Built[i].Sizes[s].Label, types[i].Sizes[s].Label);
                Assert.Equal(Built[i].Sizes[s].FileName, types[i].Sizes[s].FileName);
                Assert.Equal(Built[i].Sizes[s].Values, types[i].Sizes[s].Values);
            }
        }
    }

    [Fact]
    public void ANewSizeIsAddedToABuiltInTypeAndASameLabelReplacesIt()
    {
        var existing = Type(Built, "AU_SHS").Sizes[0];
        var csv = $"AU_SHS,45 x 45 x 2.5,,45,45,2.5,5,3\nAU_SHS,\"{existing.Label}\",{existing.FileName},{existing.Values[0]},{existing.Values[1]},9,0,0\n";
        var (types, report) = ProfileCsv.Apply(csv, Built);

        var shs = Type(types, "AU_SHS");
        Assert.Equal(1, report.Added);
        Assert.Equal(1, report.Changed);
        Assert.Equal(Type(Built, "AU_SHS").Sizes.Count + 1, shs.Sizes.Count);
        Assert.Equal("45 x 45 x 2.5", shs.Sizes[^1].Label);
        Assert.Equal("45 x 45 x 2.5", shs.Sizes[^1].FileName); // a blank file name takes the label
        Assert.Equal(9, shs.Sizes[0].Values[2]);
        Assert.NotEqual(9, Type(Built, "AU_SHS").Sizes[0].Values[2]);
    }

    [Fact]
    public void ANewTypeNeedsItsOwnLineAndTakesItsRows()
    {
        const string csv = """
            ' my own tube
            #TYPE,MY_RHS,My region,RHS - mine,MyRHS,In-house,S355,RHS,mm,RHS
            MY_RHS,100 x 50 x 4,,100,50,4,8,4
            """;
        var (types, report) = ProfileCsv.Apply(csv, Built);

        Assert.Equal(1, report.NewTypes);
        Assert.Equal(1, report.Added);
        var mine = Type(types, "MY_RHS");
        Assert.Equal("My region", mine.Region);
        Assert.Equal("RHS", mine.Shape);
        Assert.Equal([100.0, 50, 4, 8, 4], mine.Sizes[0].Values);
        Assert.Equal(Built.Count + 1, types.Count);
    }

    [Fact]
    public void SemicolonLinesReadACommaAsTheDecimalPoint()
    {
        const string csv = "#TYPE;MY_FLAT;Mine;Flat;MyFlat;In-house;S355;FLAT;mm;FLAT\nMY_FLAT;60 x 6,5;;60;6,5";
        var (types, report) = ProfileCsv.Apply(csv, Built);

        Assert.Equal(0, report.Skipped);
        Assert.Equal([60.0, 6.5], Type(types, "MY_FLAT").Sizes[0].Values);
    }

    [Fact]
    public void BadLinesAreSkippedAndTheFirstOneIsSaid()
    {
        const string csv = """
            NOPE,10,,1,2
            #TYPE,X,Mine,Flat,F,In-house,S355,NOTASHAPE,mm,
            #TYPE,X,Mine,Flat,F,In-house,S355,FLAT,cm,
            AU_SHS,40 x 40 x 2,,40,abc,2,0,0
            AU_SHS,40 x 40 x 2,,40
            AU_SHS,,,40,40,2,0,0
            """;
        var (types, report) = ProfileCsv.Apply(csv, Built);

        Assert.Equal(6, report.Skipped);
        Assert.Equal(0, report.Added);
        Assert.Equal("line 1: type 'NOPE' isn't defined (add a #TYPE line first)", report.FirstProblem);
        Assert.Contains("6 lines skipped (line 1:", report.Summary, StringComparison.Ordinal);
        Assert.Equal(Built.Sum(t => t.Sizes.Count), types.Sum(t => t.Sizes.Count));
    }

    [Fact]
    public void AFileNameIsMadeSafeAndTheByteOrderMarkIsIgnored()
    {
        var csv = "﻿AU_SHS,\"30 x 30 x 2, odd\",a/b:c,30,30,2,0,0";
        var (types, report) = ProfileCsv.Apply(csv, Built);

        Assert.Equal(1, report.Added);
        var size = Type(types, "AU_SHS").Sizes[^1];
        Assert.Equal("30 x 30 x 2, odd", size.Label);
        Assert.Equal("a-b-c", size.FileName);
    }
}
