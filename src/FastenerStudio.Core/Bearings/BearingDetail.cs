using System.Globalization;
using FastenerStudio.Core.Bearings.Catalogue;

namespace FastenerStudio.Core.Bearings;

/// <summary>
/// A standard bearing with its rings, balls or rollers, cage and seals, shaped by the same builder as the
/// catalogue's. ISO gives only the bore, outside diameter, width and corner radius: everything inside them is
/// representative, not either supplier's design.
/// </summary>
public static class BearingDetail
{
    /// <param name="internals">False for a CAD system that can't pattern the balls or rollers: they are left out
    /// even where asked for.</param>
    public static (CatalogueDetail Detail, CatalogueModel Model) Build(BearingEvaluation evaluation, bool internals = true)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (!evaluation.IsValid)
        {
            throw new ArgumentException("The bearing is not valid: " + string.Join(" ", evaluation.Problems), nameof(evaluation));
        }

        var type = evaluation.Type!;
        var (bore, outside, width) = (evaluation.Bore, evaluation.Outside, evaluation.Width);
        var (section, closure) = type.Kind switch
        {
            BearingKind.DeepGroove => ("1.1", evaluation.Closure == "noncontact" ? "seals" : evaluation.Closure),
            BearingKind.AngularContact => ("3.1", "open"),
            BearingKind.CylindricalRoller => ("6.1", "open"),
            _ => ("5.1", "open"),
        };

        static CatalogueFigure Figure(string symbol, double value) =>
            new(symbol, symbol, "mm", value.ToString("0.###", CultureInfo.InvariantCulture));
        List<CatalogueFigure> figures = [Figure("r1,2 min", evaluation.CornerRadius)];
        if (type.Kind == BearingKind.Thrust)
        {
            // The two washers need a diameter each: the shaft washer's outside and the housing washer's bore
            figures.Add(Figure("d1", outside - (0.02 * (outside - bore))));
            figures.Add(Figure("D1", bore + (0.07 * (outside - bore))));
        }

        var item = new CatalogueItem(0, 0, 0, evaluation.Designation, false, section, bore, outside, width,
            null, null, null, null, closure, false);
        var detail = new CatalogueDetail(item, type.Label, 0, figures, []);
        var model = CatalogueShape.Build(detail, options: new CatalogueOptions(internals && evaluation.Internals, evaluation.Seals))!;
        var recipe = model.Recipe with
        {
            Name = evaluation.Designation,
            Properties = evaluation.Properties,
            FileStem = evaluation.FileStem,
            Material = evaluation.Material,
        };
        return (detail, model with { Recipe = recipe });
    }
}
