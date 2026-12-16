namespace FastenerStudio.Core.Drawing;

/// <summary>What goes in the title block.</summary>
public sealed record TitleBlock(string Title, string Number, string Standard, string Material, string Detail);

/// <summary>A view before it is placed: how big it is in the part's millimetres and how to draw it.</summary>
internal sealed record ViewPlan(double MinU, double MaxU, double MinV, double MaxV, Action<View> Draw)
{
    public double Width => MaxU - MinU;

    public double Height => MaxV - MinV;
}

/// <summary>Border, title block, scale choice and view placement.</summary>
internal static class SheetLayout
{
    private static readonly (double Value, string Label)[] Scales =
    [
        (20, "20:1"), (10, "10:1"), (5, "5:1"), (2, "2:1"), (1, "1:1"), (0.5, "1:2"), (0.2, "1:5"),
        (0.1, "1:10"), (0.05, "1:20"), (0.02, "1:50"),
    ];

    // Room round a view for its dimensions, sheet mm
    private const double Left = 17;
    private const double Right = 24;
    private const double Top = 17;
    private const double Bottom = 22;

    // Where views may go: inside the border, above the title block
    private const double AreaX = 12;
    private const double AreaY = 12;
    private const double AreaHeight = 146;
    private const double AreaWidth = 273;

    /// <summary>Views are laid left to right on a shared centre line (third angle: the view from the left goes
    /// on the left), at the largest standard scale that fits.</summary>
    /// <param name="notes">Lines under the views, bottom left.</param>
    public static DrawingSheet Compose(TitleBlock title, IReadOnlyList<ViewPlan> views, IReadOnlyList<string> notes,
        double areaWidth = AreaWidth)
    {
        var sheet = new SheetBuilder();
        var (scale, label) = Scales.FirstOrDefault(s =>
            views.Sum(v => (v.Width * s.Value) + Left + Right) <= areaWidth
            && views.Max(v => v.Height * s.Value) + Top + Bottom <= AreaHeight);
        if (label is null)
        {
            (scale, label) = Scales[^1];
        }

        var total = views.Sum(v => (v.Width * scale) + Left + Right);
        var x = AreaX + Math.Max(0, (areaWidth - total) / 2);
        var highest = views.Max(v => v.MaxV);
        var lowest = views.Min(v => v.MinV);
        var axis = AreaY + (AreaHeight / 2) + ((highest + lowest) / 2 * scale);
        foreach (var plan in views)
        {
            plan.Draw(new View(sheet, scale, x + Left - (plan.MinU * scale), axis));
            x += (plan.Width * scale) + Left + Right;
        }

        for (var i = 0; i < notes.Count; i++)
        {
            sheet.Text(14, 196 - ((notes.Count - 1 - i) * 5), notes[i], 3, "start");
        }

        Border(sheet);
        Title(sheet, title, label);
        return new DrawingSheet(SheetBuilder.Width, SheetBuilder.Height, label, sheet.Paths, sheet.Texts);
    }

    private static void Border(SheetBuilder sheet)
    {
        const double outer = 5;
        const double inner = 10;
        sheet.Rectangle(LineStyle.Frame, inner, inner, SheetBuilder.Width - (2 * inner), SheetBuilder.Height - (2 * inner));
        sheet.Rectangle(LineStyle.Dimension, outer, outer, SheetBuilder.Width - (2 * outer), SheetBuilder.Height - (2 * outer));

        // Zone references, as on a SOLIDWORKS sheet: numbers along the top and bottom, letters up the sides.
        const int columns = 6;
        const int rows = 4;
        var (w, h) = ((SheetBuilder.Width - (2 * inner)) / columns, (SheetBuilder.Height - (2 * inner)) / rows);
        for (var i = 0; i < columns; i++)
        {
            var x = inner + (w * (i + 0.5));
            var number = (columns - i).ToString(System.Globalization.CultureInfo.InvariantCulture);
            sheet.Text(x, 8.6, number, 2.5);
            sheet.Text(x, 203.6, number, 2.5);
            if (i > 0)
            {
                sheet.Line(LineStyle.Dimension, inner + (w * i), outer, inner + (w * i), inner);
                sheet.Line(LineStyle.Dimension, inner + (w * i), SheetBuilder.Height - inner, inner + (w * i), SheetBuilder.Height - outer);
            }
        }

        for (var i = 0; i < rows; i++)
        {
            var y = inner + (h * (i + 0.5)) + 0.9;
            var letter = ((char)('A' + rows - 1 - i)).ToString();
            sheet.Text(7.5, y, letter, 2.5);
            sheet.Text(SheetBuilder.Width - 7.5, y, letter, 2.5);
            if (i > 0)
            {
                sheet.Line(LineStyle.Dimension, outer, inner + (h * i), inner, inner + (h * i));
                sheet.Line(LineStyle.Dimension, SheetBuilder.Width - inner, inner + (h * i), SheetBuilder.Width - outer, inner + (h * i));
            }
        }
    }

    private static void Title(SheetBuilder sheet, TitleBlock title, string scale)
    {
        const double x = 157;
        const double y = 160;
        const double width = 130;
        sheet.Rectangle(LineStyle.Frame, x, y, width, 40);
        sheet.Line(LineStyle.Dimension, x, y + 13, x + width, y + 13);
        sheet.Line(LineStyle.Dimension, x, y + 22, x + width, y + 22);
        sheet.Line(LineStyle.Dimension, x, y + 31, x + width, y + 31);

        void Label(double left, double top, string text) => sheet.Text(left + 1.2, top + 2.6, text, 1.9, "start");

        Label(x, y, "TITLE");
        sheet.Fit(x + 3, y + 9.5, title.Title, 4.2, width - 6, bold: true);
        Label(x, y + 13, "DRAWING No.");
        sheet.Fit(x + 22, y + 19.5, title.Number, 3.6, width - 25, bold: true);

        sheet.Line(LineStyle.Dimension, x + 44, y + 22, x + 44, y + 31);
        sheet.Line(LineStyle.Dimension, x + 98, y + 22, x + 98, y + 31);
        Label(x, y + 22, "STANDARD");
        sheet.Fit(x + 3, y + 29, title.Standard, 3, 39);
        Label(x + 44, y + 22, "MATERIAL");
        sheet.Fit(x + 47, y + 29, title.Material, 3, 49);
        Label(x + 98, y + 22, "GRADE / CLASS");
        sheet.Fit(x + 101, y + 29, title.Detail, 3, 27);

        foreach (var left in new[] { 26.0, 52, 74, 96 })
        {
            sheet.Line(LineStyle.Dimension, x + left, y + 31, x + left, y + 40);
        }

        Label(x, y + 31, "SCALE");
        sheet.Text(x + 13, y + 38, scale, 3.4);
        Label(x + 26, y + 31, "UNITS");
        sheet.Text(x + 39, y + 38, "mm", 3.4);
        Label(x + 52, y + 31, "SHEET");
        sheet.Text(x + 63, y + 38, "A4", 3.4);
        Label(x + 74, y + 31, "PROJECTION");
        ThirdAngle(sheet, x + 80, y + 36.8);
        sheet.Text(x + 113, y + 37, "FastenerStudio", 3, bold: true);
    }

    /// <summary>The third angle symbol: end view (two circles) left of the truncated cone, small end first.</summary>
    private static void ThirdAngle(SheetBuilder sheet, double x, double y)
    {
        sheet.Circle(LineStyle.Thin, x, y, 2.1);
        sheet.Circle(LineStyle.Thin, x, y, 1.05);
        sheet.Polyline(LineStyle.Thin, [new(x + 4, y - 1.05), new(x + 9.5, y - 2.1), new(x + 9.5, y + 2.1), new(x + 4, y + 1.05)], closed: true);
        sheet.Line(LineStyle.Centre, x - 2.9, y, x + 10.5, y);
        sheet.Line(LineStyle.Centre, x, y - 2.7, x, y + 2.7);
    }
}
