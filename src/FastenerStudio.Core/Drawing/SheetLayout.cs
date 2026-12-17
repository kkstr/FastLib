using System.Globalization;

namespace FastenerStudio.Core.Drawing;

/// <summary>What goes in the title block.</summary>
/// <param name="Number">Drawing / part number; also the CAD file number.</param>
/// <param name="Material">Drawn in capitals.</param>
/// <param name="Weight">Finished weight as shown, unit included (grams): an estimate says so, N/A when nothing is
/// known.</param>
public sealed record TitleBlock(string Title, string Number, string Material, string HeatTreatment, string SurfaceTreatment,
    string Weight);

/// <summary>A view before it is placed: draws itself about its own origin, at whatever scale it is given.</summary>
internal sealed record ViewPlan(Action<View> Draw);

/// <summary>A table beside the views: each row a name and its value (empty for a line of words).</summary>
internal sealed record SheetTable(string Heading, string Unit, IReadOnlyList<(string Label, string Value)> Rows);

/// <summary>
/// The owner's A3 drawing template (AS 1100): border with zone references, the number / projection block top
/// left and the title block along the bottom. Positions are millimetres, measured off the template.
/// Also chooses the scale and places the views.
/// </summary>
internal static class SheetLayout
{
    // Every drawing made here is a first issue
    private const string Revision = "0";

    private static readonly (double Value, string Label)[] Scales =
    [
        (20, "20:1"), (10, "10:1"), (5, "5:1"), (2, "2:1"), (1, "1:1"), (0.5, "1:2"), (0.2, "1:5"),
        (0.1, "1:10"), (0.05, "1:20"), (0.02, "1:50"),
    ];

    // Clear space, sheet mm: round the row of views, and between one view and the next
    private const double Margin = 4;
    private const double Gap = 14;

    // The empty box of the template over the title: it shows which CAD system the drawing is for
    private static readonly SheetBox LogoBox = new(292.3, 223.2, 117.7, 34.3);

    // Where views may go: below the header block, above the box over the title
    private const double AreaX = 12;
    private const double AreaY = 30;
    private const double AreaHeight = 190;
    public const double AreaWidth = 396;

    // Tables stand at the right of the sheet, over the box for the logo; the views keep left of them
    private const double TableX = 326;
    private const double TableWidth = 80;
    private const double TableTop = 14;
    private const double TableBottom = 220;
    private const double TableRow = 6.5;
    public const double AreaBesideTables = TableX - 16;

    /// <summary>Views are laid left to right on a shared centre line (third angle: the view from the left goes
    /// on the left), at the largest standard scale that fits.</summary>
    public static DrawingSheet Compose(
        TitleBlock title, IReadOnlyList<ViewPlan> views, double areaWidth = AreaWidth)
    {

        // Each scale is tried by drawing the views aside and measuring them, dimensions and all
        (double MinX, double MinY, double MaxX, double MaxY)[] Measure(double at) => [.. views.Select(plan =>
        {
            var aside = new SheetBuilder();
            plan.Draw(new View(aside, at, 0, 0));
            return aside.Extent;
        })];
        double RowWidth((double MinX, double MinY, double MaxX, double MaxY)[] boxes) =>
            boxes.Sum(b => b.MaxX - b.MinX) + (2 * Margin) + (Gap * (boxes.Length - 1));
        bool Fits((double MinX, double MinY, double MaxX, double MaxY)[] boxes) =>
            RowWidth(boxes) <= areaWidth && boxes.Max(b => -b.MinY) + boxes.Max(b => b.MaxY) + (2 * Margin) <= AreaHeight;

        // Largest scale that fits, else the smallest; its measurement is kept for placing the views.
        var (scale, label) = Scales[0];
        var measured = Measure(scale);
        for (var i = 1; i < Scales.Length && !Fits(measured); i++)
        {
            (scale, label) = Scales[i];
            measured = Measure(scale);
        }

        var sheet = new SheetBuilder();
        var spread = Math.Max(0, areaWidth - RowWidth(measured)) / (views.Count + 1); // not bunched in the middle
        var x = AreaX + Margin + spread;
        var axis = AreaY + (AreaHeight / 2) + ((measured.Max(b => -b.MinY) - measured.Max(b => b.MaxY)) / 2);
        for (var i = 0; i < views.Count; i++)
        {
            views[i].Draw(new View(sheet, scale, x - measured[i].MinX, axis));
            x += measured[i].MaxX - measured[i].MinX + Gap + spread;
        }

        Border(sheet);
        Header(sheet, title);
        Title(sheet, title, label);
        return new DrawingSheet(SheetBuilder.Width, SheetBuilder.Height, label, sheet.Paths, sheet.Texts, LogoBox);
    }

    /// <summary>The tables down the right of a sheet composed <see cref="AreaBesideTables"/> wide: a heading and its
    /// unit, then a line for each name and value. Rows close up when there are many.</summary>
    public static DrawingSheet WithTables(DrawingSheet sheet, IReadOnlyList<SheetTable> tables)
    {
        var lines = tables.Sum(t => t.Rows.Count + 1);
        var room = TableBottom - TableTop;
        var gap = lines * TableRow > room - (6 * (tables.Count - 1)) ? 3.0 : 6.0;
        var row = Math.Min(TableRow, (room - (gap * (tables.Count - 1))) / lines);
        var (size, baseline) = (3.4 * row / TableRow, 4.6 * row / TableRow);

        var drawn = new SheetBuilder();
        var y = TableTop;
        foreach (var table in tables)
        {
            var height = (table.Rows.Count + 1) * row;
            drawn.Rectangle(LineStyle.Frame, TableX, y, TableWidth, height);
            var unit = table.Unit.Length > 0;
            drawn.Fit(TableX + 2, y + baseline, table.Heading, size * 0.94, TableWidth - (unit ? 14 : 4), bold: true);
            if (unit)
            {
                drawn.Text(TableX + TableWidth - 2, y + baseline, table.Unit, size * 0.94, "end", bold: true);
            }

            for (var i = 0; i < table.Rows.Count; i++)
            {
                var (label, value) = table.Rows[i];
                var top = y + ((i + 1) * row);
                drawn.Line(LineStyle.Dimension, TableX, top, TableX + TableWidth, top);
                // The value takes the room it needs, the name the rest
                var taken = value.Length > 0 ? Math.Min(34, SheetBuilder.TextWidth(value, size) + 4) : 0;
                drawn.Fit(TableX + 2, top + baseline, label, size, TableWidth - 4 - taken);
                if (value.Length > 0)
                {
                    drawn.Fit(TableX + TableWidth - 2, top + baseline, value, size, 32, anchor: "end");
                }
            }

            y += height + gap;
        }

        return sheet with { Paths = [.. sheet.Paths, .. drawn.Paths], Texts = [.. sheet.Texts, .. drawn.Texts] };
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
        sheet.Text(83.15, 22.6, Revision, 4, "middle", bold: true);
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

        // Material and treatments
        Across(264.8, 152.9, 225.6);
        Across(279.3, 152.9, 292.3);
        Words(153.7, 260.6, "MATERIAL:", 3);
        sheet.Fit(172, 263.2, title.Material.ToUpperInvariant(), 3.6, 52, bold: true);
        Words(153.7, 268.8, "HEAT TREATMENT", 3.2);
        sheet.Fit(189.3, 275.8, title.HeatTreatment, 3.6, 68, bold: true, anchor: "middle");
        Words(153.7, 283.4, "SURFACE TREATMENT", 3.2);
        sheet.Fit(207.3, 283.4, title.SurfaceTreatment, 3.2, 34, bold: true, anchor: "middle");

        // Sign off and weight
        Across(264.8, 225.6, 292.3);
        Across(272, 225.6, 292.3);
        Down(253.4, 257.5, 279.3);
        Words(226.6, 262.7, "DRAWN BY", 3.2);
        Words(226.6, 269.9, "CHECKED BY", 3.2);
        Words(226.6, 277.2, "APPROVED BY", 3.2);
        Words(226.6, 284.4, "FINISHED WEIGHT", 3.2);
        sheet.Fit(274, 284.4, title.Weight, 3.6, 34, bold: true, anchor: "middle"); // the number, then its unit

        // Title, scale and number
        Across(270.7, 292.3, 410);
        Across(276.8, 292.3, 315.7);
        Down(315.7, 270.7, 287);
        Down(391.7, 270.7, 287);
        Words(294.2, 261.8, "TITLE:");
        // Centred in its box (292.3 to 410 across, 257.5 to 270.7 down), both ways
        sheet.Fit(351.15, 265.8, title.Title, 4.6, 114, bold: true, anchor: "middle");
        Words(293.6, 275, $"SCALE:{scale}", 3.5);
        Words(304, 281.2, "DRAWING", 3.2, "middle");
        Words(304, 285.6, "1 of 1", 3.4, "middle");
        Words(353.7, 275, "DRAWING/PART NUMBER", 3.6, "middle");
        sheet.Fit(353.7, 283.5, title.Number, 4.6, 72, bold: true, anchor: "middle");
        Words(400.85, 275, "REV No.", 3.6, "middle");
        sheet.Text(400.85, 283.5, Revision, 4.6, "middle", bold: true);
    }
}
