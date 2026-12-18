using System.Text.RegularExpressions;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Bearings.Catalogue;

// Insert bearings, rollers, needle and roller thrust bearings, and the units made of a basic bearing
public static partial class CatalogueShape
{
    private const string NoRollers = "Rollers and the cage are not modelled.";

    /// <summary>
    /// An insert bearing: a sphered outer ring, the wider inner ring offset to its locking side (+Y) by s1,
    /// seals, and the eccentric or clamp collar if it has one.
    /// </summary>
    private static Mates? Insert(
        CatalogueDetail detail, double ri, double ro,
        List<RecipeOperation> operations, List<string> notes, bool sphered = true)
    {
        var total = Figure(detail, "B1");
        var side = Figure(detail, "s1");
        var innerWidth = Figure(detail, "B") ?? (total - side) * 2; // a clamp collar table gives no B
        var outerWidth = Figure(detail, "C") ?? innerWidth;
        if (Figure(detail, "d1") / 2 is not { } shoulder || innerWidth is not (> 0 and var b)
            || outerWidth is not (> 0 and var c) || !(shoulder > ri && c < 2 * ro))
        {
            return null;
        }

        var rim = sphered ? Math.Sqrt((ro * ro) - (c * c / 4)) : ro;
        var bore = shoulder + (0.5 * (rim - shoulder));
        if (!(bore > shoulder && bore < rim - (0.02 * ro)))
        {
            return null;
        }

        // Where the inner ring lies along the axis: the raceway is at 0
        var low = side is { } s ? (total is { } overall ? s - overall : s - b) : -b / 2;
        var high = low + b;
        var corner = Math.Clamp(Figure(detail, "r1,2 min") ?? 0, 0, 0.45 * Math.Min(shoulder - ri, b / 2));
        operations.Add(Section("Inner Ring", low, high, ri, shoulder, new(corner, corner, 0, 0), null, RingSteel));
        operations.Add(new RevolveProfile("Outer Ring",
            [new(-c / 2, bore), new(c / 2, bore), new(c / 2, rim), new(-c / 2, rim)],
            Arcs: sphered ? [new(2, new(0, ro))] : null, Body: RingSteel));
        var (back, thick) = (0.06 * c, 0.1 * c);
        foreach (var (name, from) in new[] { ("Seal Back", (-c / 2) + back), ("Seal Front", (c / 2) - back - thick) })
        {
            if (!sphered && detail.Bearing.Closure == "open")
            {
                break;
            }

            operations.Add(new RevolveProfile(name,
                [new(from, shoulder), new(from + thick, shoulder), new(from + thick, bore), new(from, bore)], Body: Seal));
        }

        if (Figure(detail, "d2") / 2 is { } collar && side is { } reach && collar > ri && reach > high)
        {
            operations.Add(new RevolveProfile("Locking Collar",
                [new(high, ri), new(reach, ri), new(reach, collar), new(high, collar)], Body: SnapRingSteel));
        }

        notes.Add(sphered
            ? "The grub screws, the seals' shape and the outer ring's inside are not in the catalogue: they are left out or in proportion."
            : "The outer ring's inside and the ring's corners are not in the catalogue: they are drawn in proportion.");
        if (detail.Bearing.Section == "2.7")
        {
            notes.Add("The adapter sleeve, its taper and its nut are not modelled: the inner ring is drawn with the shaft's bore.");
        }

        notes.Add("Balls and the cage are not modelled.");
        return new Mates(low, ri, c / 2, rim);
    }

    /// <summary>A cam roller or support roller: a thick outer ring on an inner ring, with side plates where the
    /// inner part is wider than the outer ring.</summary>
    private static Mates? Roller(
        CatalogueDetail detail, double ri, double ro,
        List<RecipeOperation> operations, List<string> notes)
    {
        var overall = Figure(detail, "B");
        var outerWidth = Figure(detail, "C") ?? overall;
        if (overall is not (> 0 and var b) || outerWidth is not (> 0 and var c))
        {
            return null;
        }

        var span = ro - ri;
        var flanged = Figure(detail, "d1") / 2;
        var raceway = Figure(detail, "F") / 2;
        var inner = flanged ?? raceway ?? ri + (0.35 * span);
        var bore = flanged is { } f ? f + Math.Min(0.15, 0.02 * span)
            : Figure(detail, "E") / 2 ?? inner + (0.3 * (ro - inner));
        if (!(inner > ri && bore > inner && bore < ro))
        {
            return null;
        }

        var corner = Math.Clamp(Figure(detail, "r1,2 min") ?? 0, 0, 0.3 * Math.Min(inner - ri, b / 2));
        var outside = Math.Clamp(Figure(detail, "r3,4 min") ?? Math.Min(1, 0.05 * c), 0, 0.3 * Math.Min(ro - bore, c / 2));
        operations.Add(Section("Inner Ring", -b / 2, b / 2, ri, inner, new(corner, corner, 0, 0), null, RingSteel));
        operations.Add(Section("Outer Ring", -c / 2, c / 2, bore, ro, new(0, 0, outside, outside), null, RingSteel));
        var (back, thick) = (0.05 * c, Math.Min(1.5, 0.08 * c));
        if (detail.Bearing.Closure != "open" && flanged is null)
        {
            foreach (var (name, from) in new[] { ("Seal Back", (-c / 2) + back), ("Seal Front", (c / 2) - back - thick) })
            {
                operations.Add(new RevolveProfile(name,
                    [new(from, inner), new(from + thick, inner), new(from + thick, bore), new(from, bore)], Body: Seal));
            }
        }

        notes.Add("The crown on the running surface and the sizes inside are not in the catalogue.");
        notes.Add(NoRollers);
        return new Mates(-b / 2, ri, -c / 2, ro);
    }

    /// <summary>A stud type cam follower: the roller on the head end of its stud, B long overall.</summary>
    private static Mates? Follower(
        CatalogueDetail detail, double ri, double ro,
        List<RecipeOperation> operations, List<string> notes)
    {
        if (Figure(detail, "B") is not { } length || Figure(detail, "C") is not { } c || !(c > 0 && length > 1.3 * c))
        {
            return null;
        }

        var collar = ri + (0.6 * (ro - ri));
        var bore = ri + (0.3 * (ro - ri));
        var (head, shoulder) = (Math.Min(1.5, 0.07 * c), Math.Min(3, 0.12 * c));
        var (left, face) = ((-c / 2) - head, (c / 2) + shoulder);
        var end = left + length;
        // The roller turns between the head and the collar of the stud
        operations.Add(new RevolveProfile("Stud",
            [
                new(left, 0), new(left, collar), new(-c / 2, collar), new(-c / 2, ri), new(c / 2, ri),
                new(c / 2, collar), new(face, collar), new(face, ri), new(end, ri), new(end, 0),
            ], Body: RingSteel));
        operations.Add(Section("Roller", (-c / 2) + 0.02, (c / 2) - 0.02, bore, ro,
            new(0, 0, Math.Min(1, 0.05 * c), Math.Min(1, 0.05 * c)), null, RingSteel));
        notes.Add("The stud's thread, hex socket and head sizes are not in the catalogue: the stud is plain, in proportion.");
        notes.Add(NoRollers);
        return new Mates(face, ri, -c / 2, ro);
    }

    /// <summary>A needle roller bearing: the outer ring with its flanges (a thin cup if drawn), and the inner
    /// ring if it has one.</summary>
    private static Mates? Needle(
        CatalogueDetail detail, double ri, double ro, double h, bool drawnCup,
        List<RecipeOperation> operations, List<string> notes, string? extra = null)
    {
        var ringed = Figure(detail, "F") is not null;
        var (under, over, lip) = NeedleSizes(detail, ri, ro, h, drawnCup);
        var span = ro - under;
        if (!(span > 0 && (!ringed || under > ri)))
        {
            return null;
        }

        var wall = ro - over;
        var lipBore = under + (0.08 * span);
        var corner = Math.Clamp(Figure(detail, "r1,2 min") ?? Figure(detail, "r min") ?? 0, 0, 0.6 * Math.Min(wall, lip));
        var shell = new List<ProfilePoint>
        {
            new(h, lipBore), new(h, ro - corner), new(h - corner, ro), new(-h + corner, ro), new(-h, ro - corner),
            new(-h, lipBore), new(-h + lip, lipBore), new(-h + lip, ro - wall), new(h - lip, ro - wall), new(h - lip, lipBore),
        };
        if (corner <= 0)
        {
            shell = [new(h, lipBore), new(h, ro), new(-h, ro), .. shell.Skip(5)];
        }

        operations.Add(new RevolveProfile(drawnCup ? "Drawn Cup" : "Outer Ring", shell, Body: RingSteel));
        if (ringed)
        {
            var edge = Math.Clamp(Figure(detail, "r1,2 min") ?? 0, 0, 0.4 * Math.Min(under - ri, h));
            operations.Add(Section("Inner Ring", -h, h, ri, under, new(edge, edge, edge, edge), null, RingSteel));
        }

        notes.Add("The ring's wall and flanges are not in the catalogue: they are drawn in proportion.");
        notes.Add(extra ?? "The needles and cage are not modelled.");
        return new Mates(-h, ri, -h, ro);
    }

    /// <summary>The radius under the needles (Fw, or the inner ring's F), over them (inside the outer ring) and
    /// how thick the outer ring's end flanges are.</summary>
    private static (double Under, double Over, double Lip) NeedleSizes(
        CatalogueDetail detail, double ri, double ro, double h, bool drawnCup)
    {
        // Without an inner ring the bore is Fw, under the needles; with one, F is its outside
        var under = Figure(detail, "F") / 2 ?? ri;
        var wall = (drawnCup ? 0.3 : 0.55) * (ro - under);
        return (under, ro - wall, Math.Min(drawnCup ? wall : 0.12 * 2 * h, 0.4 * h));
    }

    /// <summary>A loose needle bearing inner ring: all its sizes are in the table.</summary>
    private static Mates NeedleInnerRing(
        CatalogueDetail detail, double ri, double ro, double h, List<RecipeOperation> operations)
    {
        var edge = Math.Clamp(Figure(detail, "r,r1,2 min") ?? 0, 0, 0.45 * Math.Min(ro - ri, h));
        operations.Add(Section("Inner Ring", -h, h, ri, ro, new(edge, edge, edge, edge), null, RingSteel));
        return new Mates(-h, ri, -h, ro);
    }

    /// <summary>Cylindrical roller thrust bearing: two flat washers B thick, the rollers' Dw between them.</summary>
    private static Mates? RollerThrust(
        CatalogueDetail detail, double ri, double ro, double h,
        List<RecipeOperation> operations, List<string> notes)
    {
        if (Figure(detail, "d1") / 2 is not { } shaft || Figure(detail, "D1") / 2 is not { } housing
            || Figure(detail, "B") is not { } thick
            || !(shaft > ri && shaft <= ro && housing >= ri && housing < ro && thick > 0 && thick < h))
        {
            return null;
        }

        var corner = Figure(detail, "r1,2 min") ?? 0;
        var back = Math.Clamp(corner, 0, 0.45 * Math.Min(shaft - ri, thick));
        var outer = Math.Clamp(corner, 0, 0.45 * Math.Min(ro - housing, thick));
        operations.Add(Section("Shaft Washer", -h, -h + thick, ri, shaft, new(back, 0, 0, 0), null, RingSteel));
        operations.Add(Section("Housing Washer", h - thick, h, housing, ro, new(0, 0, 0, outer), null, RingSteel));
        notes.Add(NoRollers);
        return new Mates(-h, ri, h, ro);
    }

    /// <summary>Spherical roller thrust bearing: the shaft washer (B) and the housing washer (C) with their
    /// inclined raceways.</summary>
    private static Mates? SphericalThrust(
        CatalogueDetail detail, double ri, double ro, double h,
        List<RecipeOperation> operations, List<string> notes)
    {
        // NSK's table gives no height for the shaft washer itself (its B1 and B2 are other things)
        var printed = Figure(detail, "B");
        if (printed is null)
        {
            notes.Add("How high the shaft washer is is not in the catalogue: it is drawn in proportion.");
        }

        var shaftHeight = printed ?? (1.26 * h);
        if (Figure(detail, "d1") / 2 is not { } shaft || Figure(detail, "D1") / 2 is not { } housing
            || Figure(detail, "C") is not { } housingHeight
            || !(shaft > ri && shaft < ro && housing > ri && housing < ro
                && shaftHeight > 0 && shaftHeight < 2 * h && housingHeight > 0 && housingHeight < 2 * h))
        {
            return null;
        }

        var corner = Figure(detail, "r1,2 min") ?? 0;
        var opening = Math.Min(housing + (0.65 * housingHeight), ro - (0.08 * (ro - ri)));
        var nose = ri + (0.15 * (shaft - ri));
        var back = Math.Clamp(corner, 0, 0.4 * Math.Min(nose - ri, 0.35 * shaftHeight));
        var outer = Math.Clamp(corner, 0, 0.4 * Math.Min(ro - housing, housingHeight));
        operations.Add(new RevolveProfile("Shaft Washer",
            [
                new(-h, ri + back), new(-h + back, ri), new(-h + shaftHeight, ri), new(-h + shaftHeight, nose),
                new(-h + (0.35 * shaftHeight), shaft), new(-h, shaft),
            ], Body: RingSteel));
        operations.Add(new RevolveProfile("Housing Washer",
            [new(h, housing), new(h, ro - outer), new(h - outer, ro), new(h - housingHeight, ro), new(h - housingHeight, opening)],
            Body: RingSteel));
        notes.Add("The raceways are not in the catalogue: they are drawn in proportion.");
        notes.Add(NoRollers);
        return new Mates(-h, ri, h, ro);
    }

    /// <summary>A basic bearing on an adapter or withdrawal sleeve: ri is the shaft, the sleeve fills up to the
    /// bearing's own bore.</summary>
    private static Mates? OnSleeve(
        CatalogueDetail detail, CatalogueDetail basic, double ri, List<RecipeOperation> operations, List<string> notes)
    {
        var bearing = basic.Bearing;
        if (bearing is not { Bore: { } bore, Outside: { } outside, Width: { } width } || !(bore / 2 > ri && outside > bore))
        {
            return null;
        }

        var (inside, ro, h) = (bore / 2, outside / 2, width / 2);
        Rings(basic, inside, ro, h, Figure(basic, "r1,2 min") ?? 0, operations, notes);
        var length = Figure(detail, "B2");
        var (from, to) = length is { } given ? (-h, -h + Math.Max(given, width)) : (-h - (0.1 * width), h + (0.35 * width));
        operations.Add(new RevolveProfile("Sleeve", [new(from, ri), new(to, ri), new(to, inside), new(from, inside)], Body: SnapRingSteel));
        notes.Add(length is null
            ? "The sleeve is drawn plain: its length, taper and nut are not in this table."
            : "The sleeve is drawn plain, at its length B2: its taper and thread are left out.");
        notes.Add("Balls or rollers and the cage are not modelled.");
        return new Mates(from, ri, -h, ro);
    }

    /// <summary>Two single row tapered roller bearings as one set: face to face (/DF) or back to back (/DB),
    /// with a spacer where they stand apart.</summary>
    private static Mates? Pair(
        CatalogueDetail detail, CatalogueDetail basic, double ri, double ro, double h, bool internals,
        List<RecipeOperation> operations, List<string> notes, PairKind? forced = null)
    {
        // A single bearing's overall width can be a little more than half the set's (its cone stands out past the cup)
        if (basic.Bearing.Width is not { } alone || !(alone > 0))
        {
            return null;
        }

        var single = Math.Min(alone, h);

        var designation = detail.Bearing.Designation;
        var faceToFace = forced is { } f ? f == PairKind.FaceToFace : designation.Contains("DF", StringComparison.Ordinal);
        var tandem = forced is { } t ? t == PairKind.Tandem : designation.Contains("/DT", StringComparison.Ordinal);

        var one = new List<RecipeOperation>();
        if (!Tapered(basic, ri, ro, single / 2, one, []))
        {
            return null;
        }

        var inside = internals && AddInternals(basic, ri, ro, single / 2, one, notes);
        var shift = h - (single / 2);
        foreach (var (side, centre) in new[] { ("Left", -shift), ("Right", shift) })
        {
            // Back to back the cups' back faces meet in the middle; face to face they point outwards
            var mirrored = !tandem && (side == "Right") != faceToFace;
            foreach (var op in one)
            {
                if (op is RevolveProfile p && !p.Name.StartsWith("Cage", StringComparison.Ordinal))
                {
                    operations.Add(Placed(p, $"{side} {p.Name}", centre, mirrored));
                }
                else if (op is PatternedRevolve pattern)
                {
                    var placed = Placed(pattern, side, centre, mirrored);
                    // The cage goes in with its pockets, built from the band they are cut from
                    if (placed.CutsFrom is { } band)
                    {
                        operations.Add(band.Profile($"{side} Cage", CageBrass));
                    }

                    operations.Add(placed);
                }
            }
        }

        // Whatever rings the arrangement leaves apart in the middle get a spacer
        var span = ro - ri;
        var cup = one.OfType<RevolveProfile>().Single(p => p.Name == "Cup");
        foreach (var (ring, from, to) in new[]
        {
            ("Cup", cup.Points[faceToFace ? 0 : 1].R, ro),
            ("Cone", ri, ri + (0.15 * span)),
        })
        {
            var left = operations.OfType<RevolveProfile>().Single(p => p.Name == "Left " + ring).Points.Max(p => p.Z);
            var right = operations.OfType<RevolveProfile>().Single(p => p.Name == "Right " + ring).Points.Min(p => p.Z);
            if (right - left > 0.05)
            {
                operations.Add(new RevolveProfile(ring + " Spacer",
                    [new(left, from), new(right, from), new(right, to), new(left, to)], Body: SnapRingSteel));
                notes.Add($"The spacer between the {ring.ToLowerInvariant()}s is drawn in proportion.");
            }
        }

        notes.Add("The raceways and ribs inside are not in the catalogue: they are drawn from the contact angle and in proportion.");
        if (!inside)
        {
            notes.Add(NoRollers);
        }

        return new Mates(-h, ri, h, ro);
    }

    private enum PairKind { BackToBack, FaceToFace, Tandem }

    /// <summary>A double row tapered roller bearing (TDO: one cup, two cones; TDI: one cone, two cups) as two single
    /// rows side by side, each half the overall width T. The table prints no width for one row's cup, so it is half of C
    /// (TDO) or half of T (TDI); the cone is half of B or of T.</summary>
    private static Mates? DoubleRow(
        CatalogueDetail detail, double ri, double ro, double h, bool internals,
        List<RecipeOperation> operations, List<string> notes)
    {
        var tdo = detail.Bearing.Section == "8.7";
        var overall = 2 * h;
        var cone = (tdo ? overall : Figure(detail, "B") ?? overall) / 2;
        var cup = (tdo ? Figure(detail, "C") / 2 : null) ?? overall / 2;
        string Text(double v) => v.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
        var figures = detail.Figures.Where(f => !(f.Symbol is "B" or "C" && f.Unit is "mm" or "mm/in."))
            .Concat([new CatalogueFigure("Width", "B", "mm", Text(cone)), new CatalogueFigure("C", "C", "mm", Text(cup))]).ToList();
        var row = detail with { Bearing = detail.Bearing with { Section = "8.1", Width = overall / 2 }, Figures = figures };
        var found = Pair(detail, row, ri, ro, h, internals, operations, notes, tdo ? PairKind.FaceToFace : PairKind.BackToBack);
        if (found is not null)
        {
            notes.Add(tdo
                ? "The two rows are drawn as two cones in one cup's place: the cup is split at the middle and the cone width is half of T."
                : "The two rows are drawn as two cups on one cone's place: the cone is split at the middle and the cup width is half of T.");
        }

        return found;
    }

    /// <summary>A single row tapered roller bearing with a flange on the cup's wide face (D1 across it, C1 thick).</summary>
    private static Mates? FlangedTapered(
        CatalogueDetail detail, double ri, double ro, double h,
        List<RecipeOperation> operations, List<string> notes)
    {
        if (!Tapered(detail, ri, ro, h, operations, notes))
        {
            return null;
        }

        var cup = operations.OfType<RevolveProfile>().First(p => p.Name == "Cup");
        if (Figure(detail, "D1") / 2 is not { } flange || Figure(detail, "C1") is not { } thick || !(flange > ro && thick > 0 && thick < h))
        {
            notes.Add("The table doesn't give this flange's size, so it is left out.");
            return new Mates(-h, ri, h, ro);
        }

        // The cup's points: front inside, back inside, then the outside corner(s) and the front outside
        var front = cup.Points[0].Z;
        var back = cup.Points[1];
        var points = new List<ProfilePoint>
        {
            cup.Points[0], back, new(h, flange), new(h - thick, flange), new(h - thick, ro), new(front, ro),
        };
        operations[operations.IndexOf(cup)] = new RevolveProfile("Cup", points, Body: RingSteel);
        return new Mates(-h, ri, h - thick, ro);
    }

    /// <summary>A needle roller bearing with a thrust bearing built in at one end: the outer ring is a shell open
    /// to the thrust end, where the shaft washer sits flush. The thrust part's height is C2 or C1.</summary>
    private static Mates? NeedleThrust(
        CatalogueDetail detail, double ri, double ro, double h,
        List<RecipeOperation> operations, List<string> notes)
    {
        var thrust = Figure(detail, "C2") ?? Figure(detail, "C1");
        var under = ri;
        var wall = 0.45 * (ro - under);
        var lip = Math.Min(0.1 * 2 * h, 0.3 * h);
        if (thrust is not (> 0 and var high) || !(high < 1.2 * h && wall > 0 && ro - wall > under + 0.2))
        {
            return null;
        }

        var inner = ro - wall;
        var bore = under + (0.08 * (ro - under));
        operations.Add(new RevolveProfile("Outer Ring",
            [new(-h, bore), new(-h, ro), new(h, ro), new(h, inner), new(-h + lip, inner), new(-h + lip, bore)], Body: RingSteel));
        operations.Add(new RevolveProfile("Thrust Washer",
            [new(h - high, under), new(h, under), new(h, inner - 0.05), new(h - high, inner - 0.05)], Body: SnapRingSteel));
        notes.Add("The ring's wall, the shaft washer's thickness and the needles, balls or rollers and their cage are not in the catalogue: they are drawn in proportion or left out.");
        return new Mates(-h, ri, -h, ro);
    }

    /// <summary>A bearing with a sensor unit on one face: the ring bearing and the sensor ring over the outer face, up to B1 overall.</summary>
    private static Mates? Encoder(
        CatalogueDetail detail, double ri, double ro, double h, double corner,
        List<RecipeOperation> operations, List<string> notes)
    {
        var mates = Rings(detail, ri, ro, h, corner, operations, notes);
        var overall = Figure(detail, "B1");
        if (Figure(detail, "D1") / 2 is { } from && Figure(detail, "D2") / 2 is { } to && overall is { } total && total > 2 * h && from < to && to < ro)
        {
            operations.Add(new RevolveProfile("Sensor Ring",
                [new(h, from), new(-h + total, from), new(-h + total, to), new(h, to)], Body: Seal));
            notes.Add("The sensor unit is drawn as a plain ring: its shape and its cable are not in the catalogue.");
        }
        else
        {
            notes.Add("The sensor unit is not modelled.");
        }

        notes.Add("Balls and the cage are not modelled.");
        return mates is { } flange ? new Mates(-h, ri, -h + flange, ro) : new Mates(-h, ri, -h, ro);
    }

    /// <summary>The oil seal unit's ring on the face of an ICOS bearing, up to its overall length C.</summary>
    private static void OilSeal(
        CatalogueDetail detail, double ri, double width, double h, List<RecipeOperation> operations, List<string> notes)
    {
        var total = Figure(detail, "C");
        if (Figure(detail, "d1") / 2 is { } from && Figure(detail, "D2") / 2 is { } to && total is { } c && c > width && from < to)
        {
            operations.Add(new RevolveProfile("Oil Seal Unit",
                [new(h, from), new(-h + c, from), new(-h + c, to), new(h, to)], Body: Seal));
            notes.Add("The oil seal unit is drawn as a plain ring: its shape is not in the catalogue.");
        }
    }

    private static PatternedRevolve Placed(PatternedRevolve pattern, string side, double centre, bool mirrored)
    {
        var flip = mirrored ? -1 : 1;
        var element = Placed(pattern.Element, $"{side} {pattern.Element.Name}", 0, mirrored);
        var band = pattern.CutsFrom is not { } b ? null : new CageBand(
            mirrored ? centre - b.ZHigh : centre + b.ZLow, mirrored ? centre - b.ZLow : centre + b.ZHigh,
            b.InnerR - (flip * b.Slope * centre), b.OuterR - (flip * b.Slope * centre), flip * b.Slope);
        return new PatternedRevolve($"{side} {pattern.Name}", element, centre + (flip * pattern.CentreZ), pattern.CentreR,
            flip * pattern.TiltDegrees, pattern.Count, band);
    }

    private static RevolveProfile Placed(RevolveProfile profile, string name, double centre, bool mirrored)
    {
        ProfilePoint Move(ProfilePoint p) => new(centre + (mirrored ? -p.Z : p.Z), p.R);
        return new RevolveProfile(name, [.. profile.Points.Select(Move)], profile.IsCut,
            profile.Arcs?.Select(a => new ProfileArc(a.Index, Move(a.Mid))).ToList(), profile.Body);
    }

    /// <summary>The designation of the basic bearing in a sleeve unit or a matched pair.</summary>
    public static string BasicDesignation(string designation)
    {
        ArgumentNullException.ThrowIfNull(designation);
        return PairSuffix().Replace(WidthCode().Replace(designation, ""), "").Trim();
    }

    // The width of a set in tenths of a millimetre or so, e.g. the T41.5 in 32008T41.5 X/DB
    [GeneratedRegex(@"(?<=\d)T[\d.]+(?=[\s/]|$)")]
    private static partial Regex WidthCode();

    [GeneratedRegex(@"/L\d+BD[FBT].*$|/D[FBT].*$")]
    private static partial Regex PairSuffix();
}
