using System.Globalization;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Bearings.Catalogue;

/// <summary>The outside of a catalogue bearing as a part to build.</summary>
/// <param name="Envelope">Only the boundary ring: this style's own shape isn't modelled yet.</param>
/// <param name="Notes">What the model leaves out or had to estimate, to be said to the user.</param>
public sealed record CatalogueModel(PartRecipe Recipe, bool Envelope, IReadOnlyList<string> Notes);

/// <summary>
/// Models a catalogue bearing from the figures on its table line: the two rings, the seals or shields, the
/// snap ring groove and ring. Each is its own solid body. Balls, rollers and cages are not modelled. Axis =
/// model Y, centred on the origin, the snap ring groove towards +Y.
/// </summary>
public static class CatalogueShape
{
    // Chapters whose bearings are two concentric rings of the same width
    private static readonly int[] TwoRings = [1, 3, 4, 6, 9, 10, 18, 20, 21];

    // Sections of those chapters that are something else: an oil sealed unit, insert bearings, bearings on sleeves
    private static readonly string[] NotTwoRings = ["1.2", "4.2", "4.3", "9.2", "9.3", "10.2", "10.3", "18.2", "18.3"];

    private static readonly SeparateBody RingSteel = new(null, 0.75, 0.76, 0.78);
    private static readonly SeparateBody Shield = new(null, 0.55, 0.57, 0.60);
    private static readonly SeparateBody Seal = new(null, 0.16, 0.13, 0.12);
    private static readonly SeparateBody SnapRingSteel = new(null, 0.25, 0.26, 0.28);

    /// <summary>Null when the table line doesn't give a bore, an outside diameter and a width to build from.</summary>
    public static CatalogueModel? Build(CatalogueDetail detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        var bearing = detail.Bearing;
        if (bearing is not { Bore: { } bore, Outside: { } outside, Width: { } width }
            || !(bore > 0 && outside > bore && width > 0))
        {
            return null;
        }

        var notes = new List<string>();
        var twoRings = TwoRings.Contains(CatalogueReader.Chapter(bearing.Section)) && !NotTwoRings.Contains(bearing.Section);
        var operations = new List<RecipeOperation>();
        var (ri, ro, h) = (bore / 2, outside / 2, width / 2);
        var corner = Figure(detail, "r1,2 min") ?? 0;

        if (twoRings)
        {
            Rings(detail, ri, ro, h, corner, operations, notes);
            notes.Add("Balls or rollers and the cage are not modelled.");
        }
        else
        {
            var r = Math.Clamp(corner, 0, 0.4 * Math.Min(ro - ri, h));
            operations.Add(Ring("Bearing Envelope", ri, ro, h, r, r, null, null));
            notes.Add("This style is modelled as its boundary ring only.");
        }

        var bodies = operations.OfType<RevolveProfile>().ToList();
        var volume = bodies.Sum(b => b.Volume());
        var bounds = bodies.Select(b => b.Bounds(PartAxis.Y)).Aggregate((a, b) => new Box3(
            Math.Min(a.MinX, b.MinX), Math.Min(a.MinY, b.MinY), Math.Min(a.MinZ, b.MinZ),
            Math.Max(a.MaxX, b.MaxX), Math.Max(a.MaxY, b.MaxY), Math.Max(a.MaxZ, b.MaxZ)));
        operations.Add(new MateReference("Shaft", -h, ri, MateAlignment.AntiAligned) { CylinderFirst = true });
        operations.Add(new MateReference("Housing", -h, ro, MateAlignment.AntiAligned) { CylinderFirst = true });

        var stem = FileStem(bearing.Designation);
        var recipe = new PartRecipe(
            "SKF " + bearing.Designation,
            operations,
            Properties(detail, stem, twoRings),
            new ExpectedGeometry(volume, bounds, bodies.Count),
            BearingEvaluator.DefaultMaterial)
        {
            FileStem = stem,
            Axis = PartAxis.Y,
        };
        return new CatalogueModel(recipe, !twoRings, notes);
    }

    public static string FileStem(string designation)
    {
        ArgumentNullException.ThrowIfNull(designation);
        char[] unsafeChars = ['/', '\\', ':', '*', '?', '"', '<', '>', '|', ','];
        return "SKF_" + string.Concat(designation.Trim().Select(c => c == ' ' ? '_' : unsafeChars.Contains(c) ? '-' : c));
    }

    private static void Rings(
        CatalogueDetail detail, double ri, double ro, double h, double corner,
        List<RecipeOperation> operations, List<string> notes)
    {
        var designation = detail.Bearing.Designation;
        var closure = detail.Bearing.Closure;
        var width = 2 * h;
        var (inner, outer) = Shoulders(detail, ri, ro, closure != "open", notes);

        // Corner radii can't be more than the wall they are on
        var innerCorner = Math.Clamp(corner, 0, 0.45 * Math.Min(inner - ri, h));
        var outerCorner = Math.Clamp(corner, 0, 0.45 * Math.Min(ro - outer, h));

        var groove = detail.Bearing.Groove ? SnapRingGroove(detail, ro, outer, h, outerCorner) : null;
        if (detail.Bearing.Groove && groove is null)
        {
            notes.Add("The table doesn't give this groove's size, so it is left out.");
        }

        operations.Add(Ring("Inner Ring", ri, inner, h, innerCorner, 0, null, RingSteel));
        operations.Add(Ring("Outer Ring", outer, ro, h, 0, outerCorner, groove, RingSteel));

        if (closure != "open")
        {
            // Set back from the face. The catalogue prints no figure for this: these are proportions by eye
            var back = Math.Clamp(0.03 * width, 0.1, 0.8);
            var thick = Math.Clamp(0.07 * width, 0.3, 2.0);
            var style = closure == "shields" || (closure == "one-side" && designation.Contains("-Z", StringComparison.Ordinal))
                ? Shield : Seal;
            var name = style == Shield ? "Shield" : "Seal";
            RevolveProfile Disc(string side, double from, double to) =>
                new($"{name} {side}", [new(from, inner), new(to, inner), new(to, outer), new(from, outer)], Body: style);

            // A single one is on the side away from the snap ring groove
            operations.Add(Disc(closure == "one-side" ? "Side" : "Back", -h + back, -h + back + thick));
            if (closure != "one-side")
            {
                operations.Add(Disc("Front", h - back - thick, h - back));
            }

            notes.Add($"The {name.ToLowerInvariant()}{(closure == "one-side" ? "" : "s")} are plain discs; their depth is not in the catalogue.");
        }

        if (groove is { } g && designation.EndsWith("NR", StringComparison.Ordinal))
        {
            var (diameter, thickness) = (Figure(detail, "D4"), Figure(detail, "f"));
            if (diameter is { } d4 && thickness is { } f && d4 / 2 > ro && f > 0 && f <= g.Width)
            {
                // Centred in the groove, its bore just clear of the rounded corners at the bottom
                var gap = (g.Width - f) / 2;
                var lift = 0.01 + (gap < g.Corner ? g.Corner - Math.Sqrt((g.Corner * g.Corner) - Math.Pow(g.Corner - gap, 2)) : 0);
                var (from, to) = (g.Low + gap, g.Low + gap + f);
                operations.Add(new RevolveProfile("Snap Ring",
                    [new(from, g.Bottom + lift), new(to, g.Bottom + lift), new(to, d4 / 2), new(from, d4 / 2)],
                    Body: SnapRingSteel));
                notes.Add("The snap ring is drawn closed: its gap is not modelled.");
            }
            else
            {
                notes.Add("The table doesn't give this snap ring's size, so it is left out.");
            }
        }
    }

    /// <summary>The radii of the two ring faces that look at each other.</summary>
    private static (double Inner, double Outer) Shoulders(
        CatalogueDetail detail, double ri, double ro, bool closed, List<string> notes)
    {
        var middle = (ri + ro) / 2;
        double? First(Func<double, bool> fits, params string[] symbols) => symbols
            .Select(s => Figure(detail, s) / 2)
            .FirstOrDefault(v => v is { } radius && fits(radius));

        // Where a cylindrical roller bearing's ring has no flange it gives its raceway, F or E, instead
        var inner = First(r => r > ri && r < middle + (0.2 * (ro - ri)), "d1", "d2", "d1,d2", "F,E", "E,F", "F");
        var outer = closed
            ? First(r => r < ro && r > middle - (0.2 * (ro - ri)), "D2", "D1,D2", "D1", "E")
            : First(r => r < ro && r > middle - (0.2 * (ro - ri)), "D1", "D1,D2", "D2", "E", "F,E", "E,F");

        if (inner is null || outer is null || inner >= outer)
        {
            notes.Add("The table doesn't give both shoulder diameters: they are estimated.");
            inner ??= ri + (0.3 * (ro - ri));
            outer ??= ro - (0.3 * (ro - ri));
            if (inner >= outer)
            {
                (inner, outer) = (ri + (0.3 * (ro - ri)), ro - (0.3 * (ro - ri)));
            }
        }

        return (inner.Value, outer.Value);
    }

    private sealed record Groove(double Low, double Width, double Bottom, double Corner);

    /// <summary>Towards the +Y face: C from the face to the groove, b wide, down to D3.</summary>
    private static Groove? SnapRingGroove(CatalogueDetail detail, double ro, double outer, double h, double outerCorner)
    {
        if (Figure(detail, "D3") is not { } diameter || Figure(detail, "b") is not { } width
            || Figure(detail, "C") is not { } fromFace)
        {
            return null;
        }

        var bottom = diameter / 2;
        var (high, low) = (h - fromFace, h - fromFace - width);
        if (!(bottom > outer && bottom < ro && width > 0 && high <= h - outerCorner && low > -h + outerCorner))
        {
            return null;
        }

        var corner = Math.Clamp(Figure(detail, "r0 max") ?? 0, 0, 0.45 * Math.Min(width, ro - bottom));
        return new Groove(low, width, bottom, corner);
    }

    /// <summary>A ring's section from radius ri to ro and -h to h: corners rounded on the bore and on the
    /// outside, and a groove in the outside if given.</summary>
    private static RevolveProfile Ring(
        string name, double ri, double ro, double h, double bore, double outside, Groove? groove, SeparateBody? body)
    {
        var points = new List<ProfilePoint>();
        var arcs = new List<ProfileArc>();
        var half = Math.Sqrt(0.5);

        // Adds a corner: from here, round to the next point, about the centre given
        void Round(ProfilePoint from, ProfilePoint to, double centreZ, double centreR, double radius, double towardZ, double towardR)
        {
            points.Add(from);
            arcs.Add(new ProfileArc(points.Count - 1, new ProfilePoint(centreZ + (towardZ * radius * half), centreR + (towardR * radius * half))));
            points.Add(to);
        }

        if (bore > 0)
        {
            Round(new(h - bore, ri), new(h, ri + bore), h - bore, ri + bore, bore, 1, -1);
        }
        else
        {
            points.Add(new(h, ri));
        }

        if (outside > 0)
        {
            Round(new(h, ro - outside), new(h - outside, ro), h - outside, ro - outside, outside, 1, 1);
        }
        else
        {
            points.Add(new(h, ro));
        }

        if (groove is { } g)
        {
            var high = g.Low + g.Width;
            var r0 = g.Corner;
            // The face side wall may start right where the face's corner radius ends
            if (high < h - outside - 1e-6)
            {
                points.Add(new(high, ro));
            }

            if (r0 > 0)
            {
                // Inside corners: the arc's centre is in the groove, and it bulges into the metal
                Round(new(high, g.Bottom + r0), new(high - r0, g.Bottom), high - r0, g.Bottom + r0, r0, 1, -1);
                Round(new(g.Low + r0, g.Bottom), new(g.Low, g.Bottom + r0), g.Low + r0, g.Bottom + r0, r0, -1, -1);
            }
            else
            {
                points.Add(new(high, g.Bottom));
                points.Add(new(g.Low, g.Bottom));
            }

            points.Add(new(g.Low, ro));
        }

        if (outside > 0)
        {
            Round(new(-h + outside, ro), new(-h, ro - outside), -h + outside, ro - outside, outside, -1, 1);
        }
        else
        {
            points.Add(new(-h, ro));
        }

        if (bore > 0)
        {
            Round(new(-h, ri + bore), new(-h + bore, ri), -h + bore, ri + bore, bore, -1, -1);
        }
        else
        {
            points.Add(new(-h, ri));
        }

        return new RevolveProfile(name, points, Arcs: arcs.Count > 0 ? arcs : null, Body: body);
    }

    private static double? Figure(CatalogueDetail detail, string symbol) =>
        TableReader.Number(detail.Figures.FirstOrDefault(f => f.Symbol == symbol && f.Unit is "mm" or "mm/in.")?.Value);

    private static Dictionary<string, string> Properties(CatalogueDetail detail, string stem, bool twoRings)
    {
        var bearing = detail.Bearing;
        static string F(double? v) => v?.ToString("0.###", CultureInfo.InvariantCulture) ?? "";
        var properties = new Dictionary<string, string>
        {
            ["Description"] = $"SKF {bearing.Designation} {F(bearing.Bore)}x{F(bearing.Outside)}x{F(bearing.Width)}",
            ["Designation"] = bearing.Designation,
            ["Supplier"] = "SKF",
            ["Type"] = detail.Title,
            ["Bore"] = F(bearing.Bore),
            ["OutsideDiameter"] = F(bearing.Outside),
            ["Width"] = F(bearing.Width),
            ["Model"] = twoRings ? "External shape" : "Boundary ring",
            ["PartNo"] = stem,
        };
        foreach (var (name, value) in new[] { ("DynamicLoadRating_kN", bearing.Dynamic), ("StaticLoadRating_kN", bearing.Static), ("LimitingSpeed_rpm", bearing.Speed), ("CatalogueMass_kg", bearing.Mass) })
        {
            if (value is not null)
            {
                properties[name] = value.Value.ToString("0.#####", CultureInfo.InvariantCulture);
            }
        }

        return properties;
    }
}
