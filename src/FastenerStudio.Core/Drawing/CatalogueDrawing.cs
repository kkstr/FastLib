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
            var overall = CatalogueReader.Chapter(bearing.Section) switch { 5 or 11 or 13 => "H ", 8 => "T ", _ => "B " };
            view.Horizontal(-h, -ro, h, -ro, 10, overall + F(2 * h));
            // The bore is dimensioned from the part that has it: a double direction thrust bearing's is inside
            var seat = model.Recipe.Operations.OfType<MateReference>().First(m => m.Name == "Shaft").SeatingFaceZ!.Value;
            view.Vertical(-ri, seat, ri, seat, -9, "d " + F(2 * ri));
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
