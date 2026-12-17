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
        List<RecipeOperation> operations, List<string> notes)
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

        var rim = Math.Sqrt((ro * ro) - (c * c / 4));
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
            Arcs: [new(2, new(0, ro))], Body: RingSteel));
        var (back, thick) = (0.06 * c, 0.1 * c);
        foreach (var (name, from) in new[] { ("Seal Back", (-c / 2) + back), ("Seal Front", (c / 2) - back - thick) })
        {
            operations.Add(new RevolveProfile(name,
                [new(from, shoulder), new(from + thick, shoulder), new(from + thick, bore), new(from, bore)], Body: Seal));
        }

        if (Figure(detail, "d2") / 2 is { } collar && side is { } reach && collar > ri && reach > high)
        {
            operations.Add(new RevolveProfile("Locking Collar",
                [new(high, ri), new(reach, ri), new(reach, collar), new(high, collar)], Body: SnapRingSteel));
        }

        notes.Add("The grub screws, the seals' shape and the outer ring's inside are not in the catalogue: they are left out or in proportion.");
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
        List<RecipeOperation> operations, List<string> notes)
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
        notes.Add("The needles and cage are not modelled.");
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
        List<RecipeOperation> operations, List<string> notes)
    {
        if (basic.Bearing.Width is not { } single || !(single > 0 && single <= h + 1e-6))
        {
            return null;
        }

        var one = new List<RecipeOperation>();
        if (!Tapered(basic, ri, ro, single / 2, one, []))
        {
            return null;
        }

        var inside = internals && AddInternals(basic, ri, ro, single / 2, one, notes);
        var faceToFace = detail.Bearing.Designation.Contains("/DF", StringComparison.Ordinal);
        var shift = h - (single / 2);
        foreach (var (side, centre) in new[] { ("Left", -shift), ("Right", shift) })
        {
            // Back to back the cups' back faces meet in the middle; face to face they point outwards
            var mirrored = (side == "Right") != faceToFace;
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
        return PairSuffix().Replace(designation, "").Trim();
    }

    [GeneratedRegex(@"(T[\d.]+)?/D[FB].*$")]
    private static partial Regex PairSuffix();
}
