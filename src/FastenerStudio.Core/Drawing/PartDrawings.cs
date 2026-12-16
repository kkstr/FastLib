using System.Globalization;
using FastenerStudio.Core.Bearings;
using FastenerStudio.Core.Profiles;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Drawing;

/// <summary>A bearing's simplified envelope: the view along its axis and a section through it.</summary>
public static class BearingDrawingSheet
{
    public static DrawingSheet Build(BearingEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        var recipe = BearingRecipe.Build(evaluation);
        var envelope = recipe.Operations.OfType<RevolveProfile>().First();
        var (ri, ro, h, r) = (evaluation.Bore / 2, evaluation.Outside / 2, evaluation.Width / 2, evaluation.CornerRadius);
        var thrust = evaluation.Type!.Kind == BearingKind.Thrust;
        static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        var section = new ViewPlan(-h, h, -ro, ro, view =>
        {
            (double U, double V)[] upper = [.. envelope.Outline(10).Select(p => (p.Z, p.R))];
            (double U, double V)[] lower = [.. upper.Select(p => (p.U, -p.V))];
            view.Section(upper);
            view.Section(lower);
            view.Poly(LineStyle.Visible, true, upper);
            view.Poly(LineStyle.Visible, true, lower);
            // Edges seen through the hole
            view.Line(LineStyle.Visible, -h + r, -ri, -h + r, ri);
            view.Line(LineStyle.Visible, h - r, -ri, h - r, ri);
            view.CentreLine(-h, 0, h, 0);
            view.Horizontal(-h, -ro + r, h, -ro + r, 9 + (r * view.Scale), (thrust ? "H " : "B ") + F(evaluation.Width));
            view.Vertical(-ri, h - r, ri, h - r, 8 + (r * view.Scale), "d " + F(evaluation.Bore));
            view.Vertical(-ro, h - r, ro, h - r, 19 + (r * view.Scale), "D " + F(evaluation.Outside));
            if (r > 0)
            {
                var at = r * (1 - Math.Sqrt(0.5));
                view.Leader(-h + at, ro - at, -8, -7, "r " + F(r));
            }
        });

        var end = new ViewPlan(-ro, ro, -ro, ro, view =>
        {
            view.Circle(LineStyle.Visible, 0, 0, ro);
            view.Circle(LineStyle.Visible, 0, 0, ri);
            if (r > 0)
            {
                view.Circle(LineStyle.Visible, 0, 0, ro - r);
                view.Circle(LineStyle.Visible, 0, 0, ri + r);
            }

            view.CentreMarks(ro);
        });

        List<string> notes =
        [
            $"{evaluation.Type.Label}: simplified envelope.",
            "Balls, rollers and seals are not modelled.",
        ];
        if (evaluation.Rating is { DynamicKn: { } c, StaticKn: { } c0 })
        {
            notes.Add($"C = {F(c)} kN, C0 = {F(c0)} kN (from your {evaluation.Supplier.ToUpperInvariant()} file).");
        }

        if (evaluation.IsCustom)
        {
            notes.Add("CUSTOM: dimensions changed from the standard.");
        }

        // The weight is the one in the supplier file, if the owner has filled it in.
        var title = new TitleBlock(evaluation.Description, evaluation.FileStem, evaluation.Standard, evaluation.Material, "Normal",
            "tolerance class", evaluation.Rating?.MassKg);
        return SheetLayout.Compose(title, [end, section], notes);
    }
}

/// <summary>A weldment profile: its cross-section with the pierce points and the catalogue dimensions.</summary>
public static class ProfileDrawingSheet
{
    private const double TableX = 326;

    public static DrawingSheet Build(ProfileEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (!evaluation.IsValid)
        {
            throw new ArgumentException("The profile has problems: " + string.Join(" ", evaluation.Problems), nameof(evaluation));
        }

        var all = evaluation.PreviewLoops.SelectMany(l => l.Points).Concat(evaluation.PiercePoints).ToList();
        var (minX, maxX) = (all.Min(p => p.X), all.Max(p => p.X));
        var (minY, maxY) = (all.Min(p => p.Y), all.Max(p => p.Y));
        var solid = evaluation.PreviewLoops.Where(l => !l.Construction).ToList();
        var (left, right) = (solid.SelectMany(l => l.Points).Min(p => p.X), solid.SelectMany(l => l.Points).Max(p => p.X));
        var (bottom, top) = (solid.SelectMany(l => l.Points).Min(p => p.Y), solid.SelectMany(l => l.Points).Max(p => p.Y));
        var midY = (minY + maxY) / 2;
        static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        // Drawn about its own middle so it sits level with the axis of the sheet.
        var section = new ViewPlan(minX, maxX, minY - midY, maxY - midY, view =>
        {
            (double U, double V)[] Loop(ProfilePreviewLoop loop) => [.. loop.Points.Select(p => (p.X, p.Y - midY))];
            view.Section([.. solid.Select(Loop)]);
            foreach (var loop in evaluation.PreviewLoops)
            {
                view.Poly(loop.Construction ? LineStyle.Centre : LineStyle.Visible, true, Loop(loop));
            }

            var mark = 1.2 / view.Scale;
            foreach (var p in evaluation.PiercePoints)
            {
                view.Line(LineStyle.Thin, p.X - mark, p.Y - midY, p.X + mark, p.Y - midY);
                view.Line(LineStyle.Thin, p.X, p.Y - midY - mark, p.X, p.Y - midY + mark);
                view.Circle(LineStyle.Thin, p.X, p.Y - midY, mark / 2);
            }

            view.Horizontal(left, minY - midY, right, minY - midY, 10, F(right - left));
            view.Vertical(bottom - midY, maxX, top - midY, maxX, 10, F(top - bottom));
        });

        var mass = evaluation.MassPerMetreKg is { } kg ? $"{kg.ToString("0.##", CultureInfo.InvariantCulture)} kg/m" : "";
        List<string> notes =
        [
            "Crosses mark the pierce points.",
            $"Area {F(evaluation.AreaMm2)} mm²" + (mass.Length > 0 ? $", {mass}." : "."),
        ];
        if (evaluation.IsCustom)
        {
            notes.Add("CUSTOM: dimensions changed from the catalogue.");
        }

        var material = evaluation.Properties.FirstOrDefault(p => p.Name == "Material")?.Value ?? "";
        var title = new TitleBlock(evaluation.Description, evaluation.FileStem, evaluation.Standard, material, evaluation.Grade);
        var sheet = SheetLayout.Compose(title, [section], notes, areaWidth: TableX - 16);
        return WithTable(sheet, evaluation);
    }

    /// <summary>The catalogue dimensions as a table beside the section.</summary>
    private static DrawingSheet WithTable(DrawingSheet sheet, ProfileEvaluation evaluation)
    {
        const double y = 14;
        const double row = 6.5;
        const double width = 80;
        var table = new SheetBuilder();
        var rows = evaluation.Dimensions.Count + 1;
        table.Rectangle(LineStyle.Frame, TableX, y, width, rows * row);
        table.Text(TableX + 2, y + 4.6, "DIMENSION", 3.2, "start", bold: true);
        table.Text(TableX + width - 2, y + 4.6, evaluation.Unit, 3.2, "end", bold: true);
        for (var i = 0; i < evaluation.Dimensions.Count; i++)
        {
            var d = evaluation.Dimensions[i];
            var top = y + ((i + 1) * row);
            table.Line(LineStyle.Dimension, TableX, top, TableX + width, top);
            // The unit is in the heading
            table.Fit(TableX + 2, top + 4.6, d.Label.Replace($" ({evaluation.Unit})", "", StringComparison.Ordinal), 3.4, width - 20);
            table.Text(TableX + width - 2, top + 4.6, d.Value.ToString("0.####", CultureInfo.InvariantCulture), 3.4, "end");
        }

        return sheet with { Paths = [.. sheet.Paths, .. table.Paths], Texts = [.. sheet.Texts, .. table.Texts] };
    }
}
