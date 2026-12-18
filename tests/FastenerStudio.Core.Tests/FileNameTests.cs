using FastenerStudio.Core.Fasteners;
using Xunit;

namespace FastenerStudio.Core.Tests;

public class FileNameTests
{
    /// <summary>A vault holds one file of one name, so two types must never make the same name. Before the tags a hex bolt,
    /// a socket head screw and a set screw of one size, length and grade did.</summary>
    [Fact]
    public void NoTwoTypesMakeTheSameFileName()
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

        Assert.True(clashes.Count == 0, $"{clashes.Count} clashes, e.g. {string.Join("; ", clashes.Take(5))}");
        Assert.True(owner.Count > 4000, "the sweep covered too little");
    }

    [Theory]
    [InlineData("iso4014", "M10", 1.5, 40.0, "8.8", "BT_M10x1.5x40_8.8_HB")]
    [InlineData("iso4017", "M10", 1.5, 40.0, "8.8", "BT_M10x1.5x40_8.8_HS")]
    [InlineData("iso4762", "M8", 1.25, 30.0, "12.9", "BT_M8x1.25x30_12.9_SH")]
    [InlineData("iso4028", "M6", 1.0, 10.0, "45H", "BT_M6x1.0x10_45H_SSD")]
    public void ABoltNameEndsWithItsTypesTag(string type, string size, double pitch, double length, string grade, string expected) =>
        Assert.Equal(expected, FastenerCatalog.Evaluate(new FastenerRequest(type, size, pitch, length, grade)).FileStem);
}
