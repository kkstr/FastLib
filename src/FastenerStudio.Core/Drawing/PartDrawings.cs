using System.Globalization;
using FastenerStudio.Core.Bearings;
using FastenerStudio.Core.Bearings.Catalogue;
using FastenerStudio.Core.Profiles;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Drawing;

/// <summary>A standard bearing picked by size: the view along its axis, a section through it and its tables.</summary>
public static class BearingDrawingSheet
{
    /// <param name="catalogue">The same bearing in its supplier's catalogue, where the program holds it: its
    /// figures go in the tables. Without it they give the standard sizes and say the rest is not held.</param>
    /// <param name="held">Whether the program holds the supplier's catalogue at all.</param>
    public static DrawingSheet Build(BearingEvaluation evaluation, CatalogueDetail? catalogue = null, bool held = false)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        var supplier = BearingSupplier.Find(evaluation.Supplier)?.Name ?? "";
        var figures = catalogue ?? Standard(evaluation);
        if (evaluation.Detailed)
        {
            var (detail, model) = BearingDetail.Build(evaluation);
            var block = new TitleBlock(evaluation.Description, evaluation.FileStem, evaluation.Material,
                TitleData.NotApplicable, TitleData.NotApplicable,
                TitleData.Weight(catalogue?.Bearing.Mass, model.Recipe.Expected!.VolumeMm3 ?? 0, evaluation.Material));
            return CatalogueDrawingSheet.Views(detail, model, block,
                CatalogueDrawingSheet.Tables(figures, supplier, CatalogueDrawingSheet.Representative(model), Unrated(held)));
        }

        var recipe = BearingRecipe.Build(evaluation);
        var envelope = recipe.Operations.OfType<RevolveProfile>().First();
        var (ri, ro, h, r) = (evaluation.Bore / 2, evaluation.Outside / 2, evaluation.Width / 2, evaluation.CornerRadius);
        var thrust = evaluation.Type!.Kind == BearingKind.Thrust;
        static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        var section = new ViewPlan(view =>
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
            view.Vertical(-ri, -h + r, ri, -h + r, -(8 + (r * view.Scale)), "d " + F(evaluation.Bore));
            view.Vertical(-ro, h - r, ro, h - r, 9 + (r * view.Scale), "D " + F(evaluation.Outside));
            if (r > 0)
            {
                var at = r * (1 - Math.Sqrt(0.5));
                view.Leader(-h + at, ro - at, -8, -7, "r " + F(r));
            }
        });

        var end = new ViewPlan(view =>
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

        var title = new TitleBlock(evaluation.Description, evaluation.FileStem, evaluation.Material,
            TitleData.NotApplicable, TitleData.NotApplicable,
            catalogue?.Bearing.Mass is { } mass ? TitleData.Weight(mass, 0, evaluation.Material) : TitleData.Weight(evaluation, envelope));
        return SheetLayout.WithTables(SheetLayout.Compose(title, [end, section], SheetLayout.AreaBesideTables),
            CatalogueDrawingSheet.Tables(figures, supplier, [("Shape", "Simplified ring")], Unrated(held)));
    }

    // A catalogue often has the bearing only with more letters after it, each with its own ratings
    private static string Unrated(bool held) =>
        held ? "No catalogue line of exactly this name" : "Load ratings, speeds, mass: not held";

    // What the ISO size and the designation alone say
    private static CatalogueDetail Standard(BearingEvaluation e)
    {
        var item = new CatalogueItem(0, 0, 0, e.Designation, false, e.Type!.Kind == BearingKind.Thrust ? "5.1" : "1.1",
            e.Bore, e.Outside, e.Width, null, null, null, null,
            e.Closure == "noncontact" ? "seals" : e.Closure, false);
        return new CatalogueDetail(item, e.Type.Label, 0,
            [new("Corner radius", "r1,2 min", "mm", e.CornerRadius.ToString("0.###", CultureInfo.InvariantCulture))], [],
            BearingSupplier.Find(e.Supplier)?.Name ?? "SKF");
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
        var section = new ViewPlan(view =>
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

        var type = ProfileCatalogue.Find(evaluation.TypeKey)!;
        var grade = evaluation.Grade;
        var title = new TitleBlock(evaluation.Description, evaluation.FileStem, TitleData.Material(type, grade),
            TitleData.HeatTreatment(type, grade), TitleData.SurfaceTreatment(type, grade), TitleData.Weight(type, evaluation));
        var sheet = SheetLayout.Compose(title, [section], areaWidth: TableX - 16);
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
