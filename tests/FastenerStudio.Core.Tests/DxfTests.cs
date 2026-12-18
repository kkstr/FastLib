using System.Globalization;
using FastenerStudio.Core.Drawing;
using FastenerStudio.Core.Fasteners;

namespace FastenerStudio.Core.Tests;

public class DxfTests
{
    private static readonly SheetBox NoLogo = new(0, 0, 1, 1);

    private static string[] Lines(string dxf) => dxf.Split("\r\n");

    /// <summary>The values of one group code within the entities of one type.</summary>
    private static List<Dictionary<int, List<string>>> Entities(string dxf, string type)
    {
        var l = Lines(dxf);
        var start = Array.IndexOf(l, "ENTITIES");
        var result = new List<Dictionary<int, List<string>>>();
        Dictionary<int, List<string>>? current = null;
        for (var i = start + 1; i + 1 < l.Length; i += 2)
        {
            var code = int.Parse(l[i].Trim(), CultureInfo.InvariantCulture);
            var value = l[i + 1];
            if (code == 0)
            {
                current = value == type ? [] : null;
                if (current is not null)
                {
                    result.Add(current);
                }

                continue;
            }

            if (current is not null)
            {
                if (!current.TryGetValue(code, out var list))
                {
                    current[code] = list = [];
                }

                list.Add(value);
            }
        }

        return result;
    }

    private static double D(Dictionary<int, List<string>> e, int code) => double.Parse(e[code][0], CultureInfo.InvariantCulture);

    private static DrawingSheet Sheet(IReadOnlyList<DrawingPath> paths, IReadOnlyList<DrawingText>? texts = null) =>
        new(420, 297, "1:1", paths, texts ?? [], NoLogo);

    [Fact]
    public void ALineKeepsItsLengthAndTheSheetIsTurnedYUp()
    {
        var dxf = DxfWriter.Write(Sheet([new DrawingPath(LineStyle.Visible, "M10 20L50 20")]));
        var line = Assert.Single(Entities(dxf, "LINE"));
        Assert.Equal("VISIBLE", line[8][0]);
        Assert.Equal(10, D(line, 10));
        Assert.Equal(277, D(line, 20));
        Assert.Equal(50, D(line, 11));
        Assert.Equal(277, D(line, 21));
    }

    [Fact]
    public void AClosedPathIsClosedAndHAndVAreFollowed()
    {
        var dxf = DxfWriter.Write(Sheet([new DrawingPath(LineStyle.Frame, "M0 0H10V5H0z")]));
        Assert.Equal(4, Entities(dxf, "LINE").Count);
    }

    [Fact]
    public void ACircleDrawnAsTwoHalvesIsOneCircle()
    {
        var dxf = DxfWriter.Write(Sheet([new DrawingPath(LineStyle.Visible, "M90 100a10 10 0 1 0 20 0a10 10 0 1 0 -20 0z")]));
        var circle = Assert.Single(Entities(dxf, "CIRCLE"));
        Assert.Equal(100, D(circle, 10));
        Assert.Equal(197, D(circle, 20));
        Assert.Equal(10, D(circle, 40));
        Assert.Empty(Entities(dxf, "ARC"));
        Assert.Empty(Entities(dxf, "LINE"));
    }

    [Fact]
    public void AQuarterArcRunsTheRightWayAfterTheFlip()
    {
        // From the top of a circle at (100, 100) r 10 round clockwise on the screen to its right: on the sheet
        // (y up) that is from 90 degrees down to 0, so the anticlockwise arc is 0 to 90.
        var dxf = DxfWriter.Write(Sheet([new DrawingPath(LineStyle.Visible, "M100 90A10 10 0 0 1 110 100")]));
        var arc = Assert.Single(Entities(dxf, "ARC"));
        Assert.Equal(100, D(arc, 10));
        Assert.Equal(197, D(arc, 20));
        Assert.Equal(10, D(arc, 40));
        Assert.Equal(0, D(arc, 50), 3);
        Assert.Equal(90, D(arc, 51), 3);
    }

    [Fact]
    public void AnArrowheadIsAFilledTriangle()
    {
        var dxf = DxfWriter.Write(Sheet([new DrawingPath(LineStyle.Arrow, "M10 10L13 9.5L13 10.5z")]));
        var solid = Assert.Single(Entities(dxf, "SOLID"));
        Assert.Equal(10, D(solid, 10));
        Assert.Equal(13, D(solid, 11));
        Assert.Equal(13, D(solid, 12));
        Assert.Equal(13, D(solid, 13));
    }

    [Fact]
    public void TextHasItsAlignmentRotationAndSymbols()
    {
        var dxf = DxfWriter.Write(Sheet([], [new DrawingText(100, 50, "⌀12.5 ±0.1 90°", 5, "middle", 90)]));
        var text = Assert.Single(Entities(dxf, "TEXT"));
        Assert.Equal("%%c12.5 %%p0.1 90%%d", text[1][0]);
        Assert.False(text.ContainsKey(72)); // always left-aligned: the start point is worked out
        Assert.Equal(270, D(text, 50)); // a clockwise quarter turn on screen is three quarters anticlockwise
        Assert.Equal(100, D(text, 10), 6);
        // centred on (100, 50) and turned a quarter clockwise: it starts half its width above that point on the page
        Assert.Equal(247 + (DxfWriter.TextWidth("\u230012.5 \u00b10.1 90\u00b0", 5) / 2), D(text, 20), 6);
        Assert.Equal(0.8, D(text, 41), 6);
        Assert.Equal(3.6, D(text, 40), 6);
    }

    [Fact]
    public void ALongerNonAsciiNameStaysAscii()
    {
        Assert.Equal("Muller x 2", DxfWriter.Encode("Müller × 2"));
        Assert.Equal("100%%%", DxfWriter.Encode("100%"));
    }

    [Fact]
    public void EveryFastenerSheetWritesWithoutAnythingUnsupported()
    {
        foreach (var type in FastenerTypes.All)
        {
            var size = FastenerTypes.SizesFor(type)[0];
            var e = FastenerCatalog.Evaluate(new FastenerRequest(type.Id, size.Label));
            if (!e.IsValid)
            {
                continue;
            }

            var dxf = DxfWriter.Write(FastenerDrawing.Build(e));
            Assert.DoesNotContain("NaN", dxf, StringComparison.Ordinal);
            Assert.EndsWith("EOF\r\n", dxf, StringComparison.Ordinal);
            Assert.All(dxf, c => Assert.True(c is '\r' or '\n' || (c >= ' ' && c <= '~'), $"{type.Id}: non-ASCII {c}"));
            Assert.NotEmpty(Entities(dxf, "LINE"));
            Assert.NotEmpty(Entities(dxf, "TEXT"));
            Assert.NotEmpty(Entities(dxf, "CIRCLE").Concat(Entities(dxf, "ARC")).Concat(Entities(dxf, "LINE")));
        }
    }
}
