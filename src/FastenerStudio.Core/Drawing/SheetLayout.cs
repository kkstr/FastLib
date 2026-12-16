using System.Globalization;

namespace FastenerStudio.Core.Drawing;

/// <summary>What goes in the title block.</summary>
/// <param name="Number">Drawing / part number; also the CAD file number.</param>
/// <param name="Standard">The standard the part is made to (not the drawing practice, which is AS 1100).</param>
/// <param name="Detail">Grade, property class or tolerance class, named by <paramref name="DetailLabel"/>.</param>
/// <param name="MassKg">Finished weight, when a real figure is known. Never an estimate.</param>
public sealed record TitleBlock(string Title, string Number, string Standard, string Material, string Detail,
    string DetailLabel = "grade", double? MassKg = null);

/// <summary>A view before it is placed: how big it is in the part's millimetres and how to draw it.</summary>
internal sealed record ViewPlan(double MinU, double MaxU, double MinV, double MaxV, Action<View> Draw)
{
    public double Width => MaxU - MinU;

    public double Height => MaxV - MinV;
}

/// <summary>
/// The owner's A3 drawing template (AS 1100): border with zone references, the number / projection block top
/// left and the title block along the bottom. Positions are millimetres, measured off the template.
/// Also chooses the scale and places the views.
/// </summary>
internal static class SheetLayout
{
    private static readonly (double Value, string Label)[] Scales =
    [
        (20, "20:1"), (10, "10:1"), (5, "5:1"), (2, "2:1"), (1, "1:1"), (0.5, "1:2"), (0.2, "1:5"),
        (0.1, "1:10"), (0.05, "1:20"), (0.02, "1:50"),
    ];

    // Room for dimensions, sheet mm: outside the row of views, and between one view and the next
    private const double Left = 19;
    private const double Right = 27;
    private const double Gap = 24;
    private const double Top = 19;
    private const double Bottom = 24;

    // Where views may go: below the header block, above the notes and the box over the title
    private const double AreaX = 12;
    private const double AreaY = 30;
    private const double AreaHeight = 190;
    public const double AreaWidth = 396;

    /// <summary>Views are laid left to right on a shared centre line (third angle: the view from the left goes
    /// on the left), at the largest standard scale that fits.</summary>
    /// <param name="notes">Lines under the views, bottom left.</param>
    public static DrawingSheet Compose(TitleBlock title, IReadOnlyList<ViewPlan> views, IReadOnlyList<string> notes,
        double areaWidth = AreaWidth)
    {
        var sheet = new SheetBuilder();
        double RowWidth(double at) => views.Sum(v => v.Width * at) + Left + Right + (Gap * (views.Count - 1));
        var (scale, label) = Scales.FirstOrDefault(s =>
            RowWidth(s.Value) <= areaWidth && views.Max(v => v.Height * s.Value) + Top + Bottom <= AreaHeight);
        if (label is null)
        {
            (scale, label) = Scales[^1];
        }

        var spread = Math.Max(0, areaWidth - RowWidth(scale)) / (views.Count + 1); // not bunched in the middle
        var x = AreaX + Left + spread;
        var highest = views.Max(v => v.MaxV);
        var lowest = views.Min(v => v.MinV);
        var axis = AreaY + (AreaHeight / 2) + ((highest + lowest) / 2 * scale);
        foreach (var plan in views)
        {
            plan.Draw(new View(sheet, scale, x - (plan.MinU * scale), axis));
            x += (plan.Width * scale) + Gap + spread;
        }

        List<string> lines = [$"Standard {title.Standard}, {title.DetailLabel} {title.Detail}.", .. notes];
        for (var i = 0; i < lines.Count; i++)
        {
            sheet.Text(13, 248 - ((lines.Count - 1 - i) * 5.5), lines[i], 3.5, "start");
        }

        Border(sheet);
        Header(sheet, title);
        Title(sheet, title, label);
        return new DrawingSheet(SheetBuilder.Width, SheetBuilder.Height, label, sheet.Paths, sheet.Texts);
    }

    private static void Border(SheetBuilder sheet)
    {
        sheet.Rectangle(LineStyle.Frame, 5, 5, 410, 287);
        sheet.Line(LineStyle.Frame, 10, 10, 410, 10);
        sheet.Line(LineStyle.Frame, 10, 10, 10, 287);
        sheet.Line(LineStyle.Frame, 410, 10, 410, 292);
        sheet.Line(LineStyle.Frame, 10, 287, 415, 287);
        sheet.Line(LineStyle.Dimension, 5, 5, 10, 10);
        sheet.Line(LineStyle.Dimension, 415, 5, 410, 10);
        sheet.Line(LineStyle.Dimension, 5, 292, 10, 287);
        sheet.Text(412.5, 290.8, "A3", 2.8);

        // Zone references: 8 to 1 across, F to A down, every 50 mm
        for (var i = 0; i < 8; i++)
        {
            var x = 35 + (50 * i);
            var number = (8 - i).ToString(CultureInfo.InvariantCulture);
            sheet.Text(x, 8.6, number, 3);
            sheet.Text(x, 290.6, number, 3);
            if (i > 0)
            {
                sheet.Line(LineStyle.Dimension, 10 + (50 * i), 5, 10 + (50 * i), 10);
                sheet.Line(LineStyle.Dimension, 10 + (50 * i), 287, 10 + (50 * i), 292);
            }
        }

        double[] rows = [10, 48.5, 98.5, 148.5, 198.5, 248.5, 287];
        for (var i = 0; i < rows.Length - 1; i++)
        {
            var y = ((rows[i] + rows[i + 1]) / 2) + 1;
            var letter = ((char)('F' - i)).ToString();
            sheet.Text(7.5, y, letter, 3);
            sheet.Text(412.5, y, letter, 3);
            if (i > 0)
            {
                sheet.Line(LineStyle.Dimension, 5, rows[i], 10, rows[i]);
                sheet.Line(LineStyle.Dimension, 410, rows[i], 415, rows[i]);
            }
        }
    }

    /// <summary>Top left: part number, revision, projection symbol and the general instructions.</summary>
    private static void Header(SheetBuilder sheet, TitleBlock title)
    {
        sheet.Line(LineStyle.Frame, 10, 26.2, 173.5, 26.2);
        foreach (var x in new[] { 74.4, 91.9, 124.4, 173.5 })
        {
            sheet.Line(LineStyle.Frame, x, 10, x, 26.2);
        }

        sheet.Text(11.2, 15, "DRAWING/PART NUMBER", 3.8, "start");
        sheet.Fit(42.2, 22.6, title.Number, 4, 62, bold: true, anchor: "middle");
        sheet.Text(75.4, 14.6, "REV No.", 3.6, "start");
        ThirdAngle(sheet);
        sheet.Text(125.6, 14.4, "DO NOT SCALE", 3.6, "start");
        sheet.Text(125.6, 18.8, "REMOVE SHARP EDGES", 3.6, "start");
        sheet.Text(127, 23.8, "REF. DOCUMENTS", 3.6, "start");
    }

    /// <summary>The third angle symbol: end view (two circles) left of the truncated cone, small end first.</summary>
    private static void ThirdAngle(SheetBuilder sheet)
    {
        sheet.Circle(LineStyle.Thin, 98, 16, 5);
        sheet.Circle(LineStyle.Thin, 98, 16, 2.6);
        sheet.Line(LineStyle.Thin, 92.8, 16, 103.6, 16);
        sheet.Line(LineStyle.Thin, 98, 10.6, 98, 21.6);
        sheet.Polyline(LineStyle.Thin, [new(106.3, 13), new(122.2, 11), new(122.2, 21), new(106.3, 19)], closed: true);
    }

    private static void Title(SheetBuilder sheet, TitleBlock title, string scale)
    {
        void Across(double y, double from, double to) => sheet.Line(LineStyle.Dimension, from, y, to, y);
        void Down(double x, double from, double to) => sheet.Line(LineStyle.Dimension, x, from, x, to);
        void Words(double x, double y, string text, double size = 3.6, string anchor = "start") => sheet.Text(x, y, text, size, anchor);

        sheet.Line(LineStyle.Frame, 10, 257.5, 410, 257.5);
        sheet.Line(LineStyle.Frame, 292.3, 223.2, 410, 223.2);
        sheet.Line(LineStyle.Frame, 292.3, 223.2, 292.3, 287);
        foreach (var x in new[] { 93.5, 152.9, 225.6 })
        {
            Down(x, 257.5, 287);
        }

        Words(13, 255, "PDM Vault:", 3.2);

        // Ownership, drawing practice, CAD file
        Across(271.1, 10, 93.5);
        Across(279.9, 10, 93.5);
        Words(51.75, 263, "THIS DRAWING REMAINS THE PROPERTY", 3.5, "middle");
        Words(51.75, 267.6, "OF THE AUTHOR", 3.5, "middle");
        Words(51.75, 274.9, "DRG. STANDARD/PRACTICE", 3.5, "middle");
        Words(51.75, 278.9, "AS 1100", 3.5, "middle");
        Words(10.8, 284.8, "CAD. FILE NUMBER:");
        sheet.Fit(46.5, 284.8, title.Number, 3.4, 46, bold: true);

        // General tolerances
        Words(94.3, 261.8, "DIMENSIONS IN MILLIMETERS", 3.5);
        Words(94.3, 266.5, "UNTOL. DIMENSIONS", 3.5);
        var row = 271.3;
        foreach (var (what, tolerance) in new[] { ("OPEN DIM", "± 0.25"), ("ONE DEC. PL.", "± 0.15"), ("TWO DEC. PL.", "± 0.10"), ("ANGULAR", "± 0°30'") })
        {
            Words(94.3, row, what, 3.5);
            Words(127, row, tolerance, 3.5);
            row += 4.75;
        }

        // Material and treatments (treatments are left for the drafter)
        Across(264.8, 152.9, 225.6);
        Across(279.3, 152.9, 292.3);
        Words(153.7, 260.6, "MATERIAL:", 3);
        sheet.Fit(172, 263.2, title.Material, 3.6, 52, bold: true);
        Words(153.7, 268.8, "HEAT TREATMENT", 3.2);
        Words(153.7, 283.4, "SURFACE TREATMENT", 3.2);

        // Sign off and weight
        Across(264.8, 225.6, 292.3);
        Across(272, 225.6, 292.3);
        Down(253.4, 257.5, 279.3);
        Words(226.6, 262.7, "DRAWN BY", 3.2);
        Words(226.6, 269.9, "CHECKED BY", 3.2);
        Words(226.6, 277.2, "APPROVED BY", 3.2);
        Words(226.6, 284.4, "FINISHED WEIGHT", 3.2);
        Words(262.5, 284.4, "Kg", 3.2);
        if (title.MassKg is { } mass)
        {
            sheet.Text(280, 284.4, mass.ToString("0.###", CultureInfo.InvariantCulture), 3.6, bold: true);
        }

        // Title, scale and number
        Across(270.7, 292.3, 410);
        Across(276.8, 292.3, 315.7);
        Down(315.7, 270.7, 287);
        Down(391.7, 270.7, 287);
        Words(294.2, 261.8, "TITLE:");
        sheet.Fit(351, 268, title.Title, 4.6, 114, bold: true, anchor: "middle");
        Words(293.6, 275, $"SCALE:{scale}", 3.5);
        Words(304, 281.2, "DRAWING", 3.2, "middle");
        Words(304, 285.6, "1 of 1", 3.4, "middle");
        Words(353.7, 275, "DRAWING/PART NUMBER", 3.6, "middle");
        sheet.Fit(353.7, 283.5, title.Number, 4.6, 72, bold: true, anchor: "middle");
        Words(400.85, 275, "REV No.", 3.6, "middle");
    }
}
