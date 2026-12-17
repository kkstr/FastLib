using System.Globalization;
using FastenerStudio.Core.Bearings.Catalogue;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Drawing;

/// <summary>A catalogue bearing as it will be built: the view along its axis and a section through it.</summary>
public static class CatalogueDrawingSheet
{
    public static DrawingSheet Build(CatalogueDetail detail, CatalogueModel model)
    {
        ArgumentNullException.ThrowIfNull(detail);
        ArgumentNullException.ThrowIfNull(model);
        var bearing = detail.Bearing;
        var bodies = model.Recipe.Operations.OfType<RevolveProfile>().ToList();
        var (ri, ro, h) = (bearing.Bore!.Value / 2, bearing.Outside!.Value / 2, bearing.Width!.Value / 2);
        static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        // The furthest anything reaches: the snap ring stands outside the bearing
        var reach = bodies.Max(b => b.Points.Max(p => p.R));

        var section = new ViewPlan(view =>
        {
            foreach (var body in bodies)
            {
                (double U, double V)[] upper = [.. body.Outline(10).Select(p => (p.Z, p.R))];
                (double U, double V)[] lower = [.. upper.Select(p => (p.U, -p.V))];
                view.Section(upper);
                view.Section(lower);
                view.Poly(LineStyle.Visible, true, upper);
                view.Poly(LineStyle.Visible, true, lower);
            }

            view.CentreLine(-h, 0, h, 0);
            view.Horizontal(-h, -ro, h, -ro, 10, "B " + F(2 * h));
            view.Vertical(-ri, -h, ri, -h, -9, "d " + F(2 * ri));
            view.Vertical(-ro, h, ro, h, 9 + ((reach - ro) * view.Scale), "D " + F(2 * ro));
        });

        var end = new ViewPlan(view =>
        {
            var radii = bodies.SelectMany(b => new[] { b.Points.Min(p => p.R), b.Points.Max(p => p.R) })
                .Append(ri).Append(ro).Distinct();
            foreach (var r in radii)
            {
                view.Circle(LineStyle.Visible, 0, 0, r);
            }

            view.CentreMarks(reach);
        });

        var title = new TitleBlock(
            model.Recipe.Properties["Description"] + (model.Envelope ? " (SIMPLIFIED)" : ""),
            model.Recipe.FileStem!, model.Recipe.Material!, TitleData.NotApplicable, TitleData.NotApplicable,
            TitleData.Weight(bearing.Mass, model.Recipe.Expected!.VolumeMm3 ?? 0, model.Recipe.Material!));
        return SheetLayout.Compose(title, [end, section]);
    }
}
