using System.Globalization;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Bearings.Catalogue;

/// <summary>The outside of a catalogue bearing as a part to build.</summary>
/// <param name="Envelope">Only the boundary ring: this style's own shape isn't modelled yet.</param>
/// <param name="Notes">What the model leaves out or had to estimate, to be said to the user.</param>
public sealed record CatalogueModel(PartRecipe Recipe, bool Envelope, IReadOnlyList<string> Notes);

/// <summary>What to build besides the outside.</summary>
/// <param name="Internals">The balls or rollers, their cage and the raceways: all estimated.</param>
/// <param name="Seals">Seals and shields with a shape, seated in a groove, in place of plain discs.</param>
public sealed record CatalogueOptions(bool Internals = false, bool Seals = false);

/// <summary>
/// Models a catalogue bearing from the figures on its table line: the two rings, the seals or shields, the
/// snap ring groove and ring, or whatever its style is made of. Each part is its own solid body. Balls, rollers and cages are
/// modelled only when asked for. Axis = model Y, centred on the origin, the snap ring groove towards +Y.
/// </summary>
public static partial class CatalogueShape
{
    // Chapters whose bearings are two concentric rings of the same width
    private static readonly int[] TwoRings = [1, 3, 4, 6, 9, 10, 18, 20, 21];

    // Sections of those chapters that are something else: an oil sealed unit, insert bearings, bearings on sleeves
    private static readonly string[] NotTwoRings = ["4.2", "4.3", "9.2", "9.3", "10.2", "10.3", "18.2", "18.3"];

    private static readonly SeparateBody RingSteel = new(null, 0.75, 0.76, 0.78);
    private static readonly SeparateBody Shield = new(null, 0.55, 0.57, 0.60);
    private static readonly SeparateBody Seal = new(null, 0.16, 0.13, 0.12);
    private static readonly SeparateBody SnapRingSteel = new(null, 0.25, 0.26, 0.28);

    /// <summary>Null when the table line doesn't give a bore, an outside diameter and a width to build from.
    /// Basic is the bearing on its own, for a sleeve unit or a matched pair (<see cref="CatalogueIndex.Basic"/>).</summary>
    public static CatalogueModel? Build(CatalogueDetail detail, CatalogueDetail? basic = null, CatalogueOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(detail);
        var bearing = detail.Bearing;
        if (bearing is not { Bore: { } bore, Outside: { } outside, Width: { } width }
            || !(bore > 0 && outside > bore && width > 0))
        {
            return null;
        }

        var notes = new List<string>();
        var operations = new List<RecipeOperation>();
        var (ri, ro, h) = (bore / 2, outside / 2, width / 2);
        var corner = Figure(detail, "r1,2 min") ?? 0;

        // Where along the axis, and on what diameter, the bearing seats on the shaft and in the housing
        var mates = new Mates(-h, ri, -h, ro);
        Mates? own = bearing.Section switch
        {
            "5.1" or "5.2" or "5.3" or "5.4" => ThrustBall(detail, ri, ro, h, operations, notes),
            "8.1" or "8.2" => Tapered(detail, ri, ro, h, operations, notes) ? new Mates(-h, ri, h, ro) : null,
            "8.3" => FlangedTapered(detail, ri, ro, h, operations, notes),
            "8.4" or "8.5" or "8.6" => basic is null ? null : Pair(detail, basic, ri, ro, h, options?.Internals == true, operations, notes),
            "8.7" or "8.8" => DoubleRow(detail, ri, ro, h, options?.Internals == true, operations, notes),
            "4.2" or "9.2" or "9.3" or "10.2" or "10.3" => basic is null ? null : OnSleeve(detail, basic, ri, operations, notes),
            "2.1" or "2.2" or "2.3" or "2.4" or "2.5" or "2.6" or "2.7" or "2.9" or "18.2" => Insert(detail, ri, ro, operations, notes),
            "4.3" => Insert(detail, ri, ro, operations, notes, sphered: false),
            "7.2" => Needle(detail, ri, ro, h, true, operations, notes),
            "7.3" or "7.4" or "7.5" or "7.6" => Needle(detail, ri, ro, h, false, operations, notes),
            "7.7" => Needle(detail, ri, ro, h, false, operations, notes, "The angular contact ball bearing half and the needles are not modelled: the inner ring is drawn over the full width."),
            "7.8" or "7.9" or "7.10" => NeedleThrust(detail, ri, ro, h, operations, notes),
            "17.1" => Encoder(detail, ri, ro, h, corner, operations, notes),
            "7.11" => NeedleInnerRing(detail, ri, ro, h, operations),
            "11.1" => RollerThrust(detail, ri, ro, h, operations, notes),
            "13.1" => SphericalThrust(detail, ri, ro, h, operations, notes),
            "14.1" or "14.2" or "15.1" or "15.2" => Roller(detail, ri, ro, operations, notes),
            "16.1" => Follower(detail, ri, ro, operations, notes),
            _ => null,
        };
        var shaped = own is not null;
        mates = own ?? mates;
        if (!shaped && TwoRings.Contains(CatalogueReader.Chapter(bearing.Section)) && !NotTwoRings.Contains(bearing.Section))
        {
            if (Rings(detail, ri, ro, h, corner, operations, notes) is { } flange)
            {
                // The housing seats against the flange's inner face
                mates = new(-h, ri, -h + flange, ro);
            }

            notes.Add("Balls or rollers and the cage are not modelled.");
            shaped = true;
            if (bearing.Section == "1.2")
            {
                OilSeal(detail, ri, width, h, operations, notes);
            }
        }

        // The insides come from the bearing on its own where the unit is one on a sleeve
        var onSleeve = bearing.Section is "4.2" or "9.2" or "9.3" or "10.2" or "10.3";
        var source = onSleeve && basic is not null ? basic : detail;
        if (shaped && options?.Internals == true && bearing.Section is not ("8.4" or "8.5" or "8.6" or "8.7" or "8.8"))
        {
            var (inside, outer, half) = onSleeve && basic?.Bearing is { Bore: { } b, Outside: { } o, Width: { } w }
                ? (b / 2, o / 2, w / 2) : (ri, ro, h);
            AddInternals(source, inside, outer, half, operations, notes);
        }

        // A needle and cage assembly is nothing but its insides
        if (!shaped && options?.Internals == true && bearing.Section is "7.1" or "12.1" or "12.2"
            && AddInternals(detail, ri, ro, h, operations, notes))
        {
            shaped = true;
            // A thrust cage is thinner than the table's B: it seats on its own faces
            if (bearing.Section is "12.1" or "12.2" && Body(operations, "Cage") is { } cage)
            {
                var face = cage.Points.Min(p => p.Z);
                mates = new Mates(face, ri, face, ro);
            }
        }

        // After the insides, which want the rings' faces whole
        if (shaped && options?.Seals == true)
        {
            ShapeSeals(operations, notes);
        }

        if (!shaped)
        {
            var r = Math.Clamp(corner, 0, 0.4 * Math.Min(ro - ri, h));
            operations.Add(Section("Bearing Envelope", -h, h, ri, ro, new(r, r, r, r), null, null));
            notes.Add("This style is modelled as its boundary ring only.");
        }

        // Cages and their pockets are made first, while nothing else is there for a pocket to cut
        operations = [.. operations.OrderBy(o => o is PatternedRevolve { CutsFrom: not null } || o.Name.Contains("Cage", StringComparison.Ordinal) ? 0 : 1)];

        var bodies = operations.OfType<RevolveProfile>().ToList();
        var patterns = operations.OfType<PatternedRevolve>().ToList();
        var elements = patterns.Where(p => p.CutsFrom is null).ToList();
        var volume = bodies.Sum(b => b.Volume()) + patterns.Sum(p => p.Volume());
        var bounds = bodies.Select(b => b.Bounds(PartAxis.Y)).Concat(elements.Select(p => p.Bounds(PartAxis.Y))).Aggregate((a, b) => new Box3(
            Math.Min(a.MinX, b.MinX), Math.Min(a.MinY, b.MinY), Math.Min(a.MinZ, b.MinZ),
            Math.Max(a.MaxX, b.MaxX), Math.Max(a.MaxY, b.MaxY), Math.Max(a.MaxZ, b.MaxZ)));
        operations.Add(new MateReference("Shaft", mates.ShaftZ, mates.ShaftR, MateAlignment.AntiAligned) { CylinderFirst = true });
        operations.Add(new MateReference("Housing", mates.HousingZ, mates.HousingR, MateAlignment.AntiAligned) { CylinderFirst = true });

        var stem = FileStem(bearing.Designation, detail.Supplier);
        var recipe = new PartRecipe(
            detail.Supplier + " " + bearing.Designation,
            operations,
            Properties(detail, stem, shaped),
            new ExpectedGeometry(volume, bounds, bodies.Count + elements.Sum(p => p.Count)),
            BearingEvaluator.DefaultMaterial)
        {
            FileStem = stem,
            Axis = PartAxis.Y,
        };
        return new CatalogueModel(recipe, !shaped, notes);
    }

    public static string FileStem(string designation, string supplier = "SKF")
    {
        ArgumentNullException.ThrowIfNull(designation);
        char[] unsafeChars = ['/', '\\', ':', '*', '?', '"', '<', '>', '|', ','];
        return supplier + "_" + string.Concat(designation.Trim().Select(c => c == ' ' ? '_' : unsafeChars.Contains(c) ? '-' : c));
    }

    /// <summary>The width of the outer ring's flange, where it has one.</summary>
    private static double? Rings(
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

        // A flanged bearing's flange is on the outer ring, at the -Y face
        var flange = Figure(detail, "Df") is { } df && Figure(detail, "Cf") is { } cf && df / 2 > ro && cf > 0 && cf < h
            ? new Flange(df / 2, cf) : null;
        if (flange is null && Figure(detail, "Df") is not null)
        {
            notes.Add("The table doesn't give this flange's size, so it is left out.");
        }

        operations.Add(Section("Inner Ring", -h, h, ri, inner, new(innerCorner, innerCorner, 0, 0), null, RingSteel));
        operations.Add(Section("Outer Ring", -h, h, outer, ro, new(0, 0, flange is null ? outerCorner : 0, outerCorner), groove, RingSteel, flange));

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

        return flange?.Width;
    }

    private sealed record Flange(double R, double Width);

    private sealed record Mates(double ShaftZ, double ShaftR, double HousingZ, double HousingR);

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

    /// <summary>
    /// A thrust ball bearing's washers, or null if the table doesn't give their diameters. Single direction:
    /// the shaft washer towards -Y and the housing washer towards +Y. Double direction: the shaft washer in
    /// the middle and a housing washer each side. A sphered housing washer comes from R and D2.
    /// </summary>
    private static Mates? ThrustBall(
        CatalogueDetail detail, double ri, double ro, double h,
        List<RecipeOperation> operations, List<string> notes)
    {
        var middle = Figure(detail, "B") / 2;
        var bore = Figure(detail, "D1") / 2;
        // The shaft washer's outside: d1, or for a double direction bearing (not printed) just inside D
        var shaft = middle is null ? Figure(detail, "d1") / 2 : ro - Math.Min(0.1, 0.02 * (ro - ri));
        if (shaft is not { } shaftOutside || bore is not { } housingBore
            || !(shaftOutside > ri && shaftOutside <= ro && housingBore >= ri && housingBore < ro)
            || middle is <= 0 || middle >= 0.8 * h)
        {
            return null;
        }

        // How the height is shared between the washers and the balls isn't printed
        var half = middle ?? 0;
        var thick = middle is null ? 0.7 * h : 0.54 * (h - half);
        var corner = Figure(detail, "r1,2 min") ?? 0;
        var outerCorner = Math.Clamp(corner, 0, 0.45 * Math.Min(ro - housingBore, thick));

        RevolveProfile Housing(string name, double end)
        {
            var flat = Figure(detail, "D2") / 2;
            var sphere = Figure(detail, "R");
            if (sphere is { } radius && flat is { } from && from > housingBore && from < ro && radius > ro)
            {
                double At(double r) => h - (Math.Sqrt((radius * radius) - (from * from)) - Math.Sqrt((radius * radius) - (r * r)));
                var inside = h - thick;
                if (At(ro) > inside + (0.1 * thick))
                {
                    var mid = (from + ro) / 2;
                    return new RevolveProfile(name,
                        [new(end * inside, housingBore), new(end * inside, ro), new(end * At(ro), ro), new(end * h, from), new(end * h, housingBore)],
                        Arcs: [new(2, new(end * At(mid), mid))], Body: RingSteel);
                }
            }

            var corners = end > 0 ? new Corners(0, 0, 0, outerCorner) : new Corners(0, 0, outerCorner, 0);
            return end > 0
                ? Section(name, h - thick, h, housingBore, ro, corners, null, RingSteel)
                : Section(name, -h, -h + thick, housingBore, ro, corners, null, RingSteel);
        }

        if (middle is null)
        {
            var back = Math.Clamp(corner, 0, 0.45 * Math.Min(shaftOutside - ri, thick));
            operations.Add(Section("Shaft Washer", -h, -h + thick, ri, shaftOutside, new(back, 0, 0, 0), null, RingSteel));
            operations.Add(Housing("Housing Washer", 1));
        }
        else
        {
            var r = Math.Clamp(Figure(detail, "r3,4 min") ?? 0, 0, 0.45 * Math.Min(shaftOutside - ri, half));
            operations.Add(Section("Shaft Washer", -half, half, ri, shaftOutside, new(r, r, 0, 0), null, RingSteel));
            operations.Add(Housing("Housing Washer Back", -1));
            operations.Add(Housing("Housing Washer Front", 1));
            notes.Add("The shaft washer's outside diameter is not in the catalogue: it is drawn just inside D.");
        }

        if (Figure(detail, "R") is not null && !operations.OfType<RevolveProfile>().Any(p => p.Name.StartsWith("Housing", StringComparison.Ordinal) && p.Points.Count == 5 && p.Arcs is not null))
        {
            notes.Add("The sphered face could not be drawn from these figures: the washer is flat.");
        }

        notes.Add("How thick the washers are is not in the catalogue: they are drawn in proportion.");
        notes.Add("Balls and the cage are not modelled.");
        return new Mates(middle is null ? -h : -half, ri, h, ro);
    }

    /// <summary>
    /// A single row tapered roller bearing: the cone (inner ring), its back face towards -Y, and the cup
    /// (outer ring), its back face towards +Y. The cup's raceway is at the contact angle from e
    /// (e = 1.5 tan angle). False if the table doesn't give enough.
    /// </summary>
    private static bool Tapered(
        CatalogueDetail detail, double ri, double ro, double h,
        List<RecipeOperation> operations, List<string> notes)
    {
        var e = TableReader.Number(detail.Figures.FirstOrDefault(f => f.Symbol == "e")?.Value);
        // Where the table gives no rib diameter it is put half way across, then kept clear of the cup
        var rib = Figure(detail, "d1") / 2 ?? (ri + (0.5 * (ro - ri)));
        if (Figure(detail, "B") is not { } coneWidth
            || Figure(detail, "C") is not { } cupWidth || e is not (> 0 and < 2)
            // A cone can be a little wider than the whole bearing: its front face then stands out past the cup
            || !(rib > ri && rib < ro && coneWidth > 0 && coneWidth <= 2.8 * h && cupWidth > 0 && cupWidth <= 2 * h))
        {
            return false;
        }

        var span = ro - ri;
        var slope = e.Value / 1.5;

        // Where the raceways are isn't printed: the cup's is put a quarter of the wall in from the outside
        var rise = slope * cupWidth / 2;
        var mean = Math.Min(ro - (0.25 * span), ro - (0.06 * span) - rise);
        var (cupFront, cupBack) = (mean + rise, mean - rise);
        var front = h - cupWidth;
        double Cup(double z) => cupBack + (slope * (h - z));

        // The cone: a rib of the table's d1, the raceway falling towards the front at a shallower angle, a small rib
        var (start, stop, end) = (-h + (0.18 * coneWidth), -h + (0.85 * coneWidth), -h + coneWidth);
        rib = Math.Min(rib, Cup(Math.Max(start, front)) - (0.05 * span));
        var big = rib - (0.1 * span);
        var small = big - (0.6 * slope * (stop - start));
        var lip = Math.Min(small + (0.06 * span), Cup(Math.Max(end, front)) - (0.05 * span));
        if (!(small > ri + (0.04 * span) && big < Cup(start) && lip > small && cupBack > ri))
        {
            // A thick cone with a thin wall under its rib (the big double row ones): the raceway steps and falls by
            // a share of the wall instead
            big = rib - Math.Min(0.1 * span, 0.25 * (rib - ri));
            small = big - Math.Min(0.6 * slope * (stop - start), 0.4 * (big - ri));
            lip = Math.Min(small + (0.06 * span), Cup(Math.Max(end, front)) - (0.05 * span));
            if (!(small > ri + (0.04 * span) && big < Cup(start) && lip > small && cupBack > ri))
            {
                return false;
            }
        }

        var bore = Math.Clamp(Figure(detail, "r1,2 min") ?? 0, 0, 0.45 * Math.Min(rib - ri, start + h));
        var outside = Math.Clamp(Figure(detail, "r3,4 min") ?? 0, 0, 0.45 * Math.Min(ro - cupBack, cupWidth));
        var cone = new List<ProfilePoint>();
        var arcs = new List<ProfileArc>();
        cone.AddRange([new(-h, rib), new(start, rib), new(start, big), new(stop, small), new(stop, lip), new(end, lip), new(end, ri)]);
        if (bore > 0)
        {
            var c = bore * Math.Sqrt(0.5);
            cone.Add(new(-h + bore, ri));
            cone.Add(new(-h, ri + bore));
            arcs.Add(new(cone.Count - 2, new(-h + bore - c, ri + bore - c)));
        }
        else
        {
            cone.Add(new(-h, ri));
        }

        operations.Add(new RevolveProfile("Cone", cone, Arcs: arcs.Count > 0 ? arcs : null, Body: RingSteel));

        var cup = new List<ProfilePoint> { new(front, cupFront), new(h, cupBack) };
        ProfileArc? round = null;
        if (outside > 0)
        {
            var c = outside * Math.Sqrt(0.5);
            cup.Add(new(h, ro - outside));
            cup.Add(new(h - outside, ro));
            round = new(2, new(h - outside + c, ro - outside + c));
        }
        else
        {
            cup.Add(new(h, ro));
        }

        cup.Add(new(front, ro));
        operations.Add(new RevolveProfile("Cup", cup, Arcs: round is null ? null : [round], Body: RingSteel));
        notes.Add("The raceways and ribs inside are not in the catalogue: they are drawn from the contact angle and in proportion.");
        notes.Add("Rollers and the cage are not modelled.");
        return true;
    }

    /// <summary>Corner radii of a ring's section: on the bore and on the outside, at its -Y and +Y faces.</summary>
    private sealed record Corners(double BoreLow, double BoreHigh, double OutsideLow, double OutsideHigh);

    /// <summary>A ring's section from radius ri to ro and from low to high along the axis, with rounded corners
    /// and a groove in the outside if given.</summary>
    private static RevolveProfile Section(
        string name, double low, double high, double ri, double ro, Corners corners, Groove? groove, SeparateBody? body,
        Flange? flange = null)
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

        var (a, b, c, d) = (corners.BoreHigh, corners.OutsideHigh, corners.OutsideLow, corners.BoreLow);
        if (a > 0)
        {
            Round(new(high - a, ri), new(high, ri + a), high - a, ri + a, a, 1, -1);
        }
        else
        {
            points.Add(new(high, ri));
        }

        if (b > 0)
        {
            Round(new(high, ro - b), new(high - b, ro), high - b, ro - b, b, 1, 1);
        }
        else
        {
            points.Add(new(high, ro));
        }

        if (groove is { } g)
        {
            var top = g.Low + g.Width;
            var r0 = g.Corner;
            // The face side wall may start right where the face's corner radius ends
            if (top < high - b - 1e-6)
            {
                points.Add(new(top, ro));
            }

            if (r0 > 0)
            {
                // Inside corners: the arc's centre is in the groove, and it bulges into the metal
                Round(new(top, g.Bottom + r0), new(top - r0, g.Bottom), top - r0, g.Bottom + r0, r0, 1, -1);
                Round(new(g.Low + r0, g.Bottom), new(g.Low, g.Bottom + r0), g.Low + r0, g.Bottom + r0, r0, -1, -1);
            }
            else
            {
                points.Add(new(top, g.Bottom));
                points.Add(new(g.Low, g.Bottom));
            }

            points.Add(new(g.Low, ro));
        }

        if (flange is not null)
        {
            points.AddRange([new(low + flange.Width, ro), new(low + flange.Width, flange.R), new(low, flange.R)]);
        }
        else if (c > 0)
        {
            Round(new(low + c, ro), new(low, ro - c), low + c, ro - c, c, -1, 1);
        }
        else
        {
            points.Add(new(low, ro));
        }

        if (d > 0)
        {
            Round(new(low, ri + d), new(low + d, ri), low + d, ri + d, d, -1, -1);
        }
        else
        {
            points.Add(new(low, ri));
        }

        return new RevolveProfile(name, points, Arcs: arcs.Count > 0 ? arcs : null, Body: body);
    }

    private static double? Figure(CatalogueDetail detail, string symbol) =>
        TableReader.Number(detail.Figures.FirstOrDefault(f => f.Symbol == symbol && f.Unit is "mm" or "mm/in.")?.Value);

    private static Dictionary<string, string> Properties(CatalogueDetail detail, string stem, bool shaped)
    {
        var bearing = detail.Bearing;
        static string F(double? v) => v?.ToString("0.###", CultureInfo.InvariantCulture) ?? "";
        var properties = new Dictionary<string, string>
        {
            ["Description"] = $"{detail.Supplier} {bearing.Designation} {F(bearing.Bore)}x{F(bearing.Outside)}x{F(bearing.Width)}",
            ["Designation"] = bearing.Designation,
            ["Supplier"] = detail.Supplier,
            ["Type"] = detail.Title,
            ["Bore"] = F(bearing.Bore),
            ["OutsideDiameter"] = F(bearing.Outside),
            ["Width"] = F(bearing.Width),
            ["Model"] = shaped ? "External shape" : "Boundary ring",
            ["PartNo"] = stem,
        };
        foreach (var (name, value) in new[] { ("DynamicLoadRating_kN", bearing.Dynamic), ("StaticLoadRating_kN", bearing.Static), ("LimitingSpeed_rpm", bearing.Speed), ("CatalogueMass_g", bearing.Mass * 1000) })
        {
            if (value is not null)
            {
                properties[name] = Math.Round(value.Value, 5).ToString("0.#####", CultureInfo.InvariantCulture);
            }
        }

        return properties;
    }
}
