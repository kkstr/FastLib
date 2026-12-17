using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Bearings.Catalogue;

// Seals and shields with a shape, seated in a groove of the outer ring, in place of the plain discs
public static partial class CatalogueShape
{
    private static void ShapeSeals(List<RecipeOperation> operations, List<string> notes)
    {
        var discs = operations.OfType<RevolveProfile>()
            .Where(p => p.Points.Count == 4 && (p.Name.StartsWith("Seal ", StringComparison.Ordinal) || p.Name.StartsWith("Shield ", StringComparison.Ordinal)))
            .ToList();
        var done = false;
        foreach (var disc in discs)
        {
            if (Body(operations, "Outer Ring") is not { } outerRing)
            {
                break;
            }

            var (from, to) = (disc.Points.Min(p => p.Z), disc.Points.Max(p => p.Z));
            var (inner, outer) = (disc.Points.Min(p => p.R), disc.Points.Max(p => p.R));
            var (thick, span) = (to - from, outer - inner);

            // The groove can't go more than half way to whatever is cut into the outside of the ring there
            var room = outerRing.Points.Where(p => p.R > outer + 0.01).Select(p => p.R - outer).DefaultIfEmpty(0).Min();
            var depth = Math.Min(Math.Min(0.14 * span, 0.6 * thick), 0.5 * room);
            if (depth < 0.03 || SquareGroove(outerRing, outer, from, to, outer + depth) is not { } grooved)
            {
                continue;
            }

            // u runs from the outer face of the seal inwards
            var back = from < 0;
            ProfilePoint At(double u, double r) => new(back ? from + u : to - u, r);
            var shield = disc.Name.StartsWith("Shield", StringComparison.Ordinal);
            var sheet = Math.Max(0.35 * thick, Math.Min(0.15, thick));
            List<ProfilePoint> points = shield
                ?
                [
                    // Pressed sheet: rolled into the groove, clear of the inner ring
                    At(0, outer + depth), At(thick, outer + depth), At(thick, outer - (0.06 * span)),
                    At(sheet, outer - (0.18 * span)), At(sheet, inner + (0.04 * span)), At(0, inner + (0.04 * span)),
                ]
                :
                [
                    // Moulded rubber: a bead in the groove, a thinner web and a lip on the inner ring
                    At(0, outer + depth), At(thick, outer + depth), At(thick, outer), At(0.6 * thick, outer - (0.12 * span)),
                    At(0.6 * thick, inner + (0.22 * span)), At(thick, inner + (0.12 * span)), At(thick, inner),
                    At(0.55 * thick, inner), At(0, inner + (0.14 * span)),
                ];

            Swap(operations, outerRing, grooved);
            Swap(operations, disc, new RevolveProfile(disc.Name, points, Body: disc.Body));
            done = true;
        }

        if (done)
        {
            notes.RemoveAll(n => n.Contains("are plain discs", StringComparison.Ordinal));
            notes.Add("The shape and depth of the seals or shields are not in the catalogue: they are representative.");
        }
    }
}
