using FastenerStudio.Core.Bearings;
using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Misc;
using FastenerStudio.Core.Profiles;
using Xunit;

namespace FastenerStudio.Core.Tests;

public class FileNameTests
{
    /// <summary>A vault holds one file of one name, so two types must never make the same name. Before the tags a hex bolt,
    /// a socket head screw and a set screw of one size, length and grade did.</summary>
    [Fact]
    public void NoTwoTypesMakeTheSameFileName()
    {
        var (owner, clashes) = Fasteners();
        Assert.True(clashes.Count == 0, $"{clashes.Count} clashes, e.g. {string.Join("; ", clashes.Take(5))}");
        Assert.True(owner.Count > 4000, "the sweep covered too little");
    }

    /// <summary>Every fastener's name, with its type.</summary>
    private static (Dictionary<string, string> Owner, List<string> Clashes) Fasteners()
    {
        var owner = new Dictionary<string, string>();
        var clashes = new List<string>();
        foreach (var type in FastenerTypes.All)
        {
            foreach (var size in FastenerTypes.SizesFor(type))
            {
                var options = FastenerCatalog.Options(type.Id, size.Label);
                if (options is null)
                {
                    continue;
                }

                IReadOnlyList<double?> pitches = options.Pitches.Count == 0 ? [null] : [.. options.Pitches.Select(p => (double?)p.Value)];
                IReadOnlyList<double?> lengths = options.Lengths.Count == 0 ? [null] : [.. options.Lengths.Select(l => (double?)l)];
                foreach (var pitch in pitches)
                {
                    foreach (var length in lengths)
                    {
                        foreach (var grade in type.Grades)
                        {
                            var evaluation = FastenerCatalog.Evaluate(new FastenerRequest(type.Id, size.Label, pitch, length, grade));
                            if (!evaluation.IsValid)
                            {
                                continue;
                            }

                            if (owner.TryGetValue(evaluation.FileStem, out var other) && other != type.Id)
                            {
                                clashes.Add($"{evaluation.FileStem}: {other} and {type.Id}");
                            }
                            else
                            {
                                owner[evaluation.FileStem] = type.Id;
                            }
                        }
                    }
                }
            }
        }

        return (owner, clashes);
    }

    /// <summary>The whole weldment catalogue, against itself and everything else that can be in the same vault. Names without
    /// their extension, though a vault tells .SLDLFP from .SLDPRT.</summary>
    [Fact]
    public void NoProfileSharesItsNameWithAnyOtherPart()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var clashes = new List<string>();
        void Add(string name, string part)
        {
            if (!names.TryAdd(name, part) && names[name] != part)
            {
                clashes.Add($"{name}: {names[name]} and {part}");
            }
        }

        foreach (var (name, type) in Fasteners().Owner)
        {
            Add(name, type);
        }

        foreach (var type in MiscData.Types)
        {
            foreach (var size in type.Sizes)
            {
                foreach (var material in type.Materials)
                {
                    Add(MiscEvaluator.Evaluate(new MiscRequest(type.Id, size.Key, Material: material.Id)).FileStem, $"{type.Id} {size.Key} {material.Id}");
                }
            }
        }

        foreach (var supplier in (string[])["skf", "nsk"])
        {
            foreach (var type in BearingData.Types)
            {
                foreach (var series in type.Series)
                {
                    foreach (var closure in BearingSupplier.Find(supplier)!.ClosuresFor(type))
                    {
                        foreach (var item in BearingBatchPlanner.Plan(new BearingBatchRequest(supplier, type.Id, series.Key, closure.Id)).Where(i => i.IsValid))
                        {
                            Add(Path.GetFileNameWithoutExtension(item.FileName), $"{supplier} {type.Id} {item.Label}");
                        }
                    }
                }
            }
        }

        var others = names.Count;
        var profiles = 0;
        foreach (var item in ProfileCatalogue.BuiltIn.SelectMany(t => ProfileBatchPlanner.Plan(new ProfileBatchRequest(t.Key))))
        {
            profiles++;
            Assert.True(item.IsValid, item.Label);
            Assert.DoesNotContain(item.FileName, c => "\\/:*?\"<>|;".Contains(c, StringComparison.Ordinal) || c is < ' ' or > '~');
            Assert.True(item.FileName.Length <= 50, item.FileName);
            Add(item.FileName[..^ProfileBatchPlanner.Extension.Length], item.Label);
        }

        Assert.True(clashes.Count == 0, $"{clashes.Count} clashes, e.g. {string.Join("; ", clashes.Take(5))}");
        Assert.True(others > 5000 && profiles == names.Count - others && profiles > 1400, $"{others} parts and {profiles} profiles");
    }

    [Theory]
    [InlineData("AU_CHS", "26.9x2.0", "26.9x2.0_CHS_AS-NZS1163")]
    [InlineData("EU_CHS", "26.9x2.0", "26.9x2.0_CHS_EN10219")]
    [InlineData("AU_UB", "150UB14.0", "150UB14.0_AS-NZS3679.1")]
    [InlineData("US_W", "W4x13", "W4x13_ASTM-A6")]
    [InlineData("AU_CEE", "C10010", "C10010_AS-NZS4600")]
    [InlineData("US_PIPE40", "NPS4_Sch40", "NPS4_Sch40_Pipe_ASME-B36.10M")]
    [InlineData("AU_STRUT", "41x41x2.5", "41x41x2.5_Strut_AS-NZS")]
    [InlineData("AL_TSLOT", "20x20_S6", "20x20_S6_T-slot_Aluminium")]
    [InlineData("AL_SHS", "20x20x1.6", "20x20x1.6_Square-tube_AS-NZS1866")]
    [InlineData("AU_MGP", "70x35", "70x35_Timber-MGP10_AS-NZS1748")]
    [InlineData("AU_CHS", "mine_CHS_AS-NZS1163", "mine_CHS_AS-NZS1163")]
    public void AProfilesNameHasTheTypeAndTheStandard(string type, string size, string expected) =>
        Assert.Equal(expected, ProfileNames.Stem(ProfileCatalogue.Find(type)!, size));

    [Theory]
    [InlineData("iso4014", "M10", 1.5, 40.0, "8.8", "BT_M10x1.5x40_8.8_HB")]
    [InlineData("iso4017", "M10", 1.5, 40.0, "8.8", "BT_M10x1.5x40_8.8_HS")]
    [InlineData("iso4762", "M8", 1.25, 30.0, "12.9", "BT_M8x1.25x30_12.9_SH")]
    [InlineData("iso4028", "M6", 1.0, 10.0, "45H", "BT_M6x1.0x10_45H_SSD")]
    public void ABoltNameEndsWithItsTypesTag(string type, string size, double pitch, double length, string grade, string expected) =>
        Assert.Equal(expected, FastenerCatalog.Evaluate(new FastenerRequest(type, size, pitch, length, grade)).FileStem);
}
