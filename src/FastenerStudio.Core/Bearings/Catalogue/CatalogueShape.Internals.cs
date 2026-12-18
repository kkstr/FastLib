using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Bearings.Catalogue;

/// <summary>
/// Balls or rollers, their cage, and the raceways that hold them. The catalogue gives the outside of a
/// bearing, a few shoulder and raceway diameters and, rarely, a roller size: everything else here is an
/// estimate, sized to fit what is given.
/// </summary>
public static partial class CatalogueShape
{
    private static readonly SeparateBody ElementSteel = new(null, 0.86, 0.87, 0.90);
    private static readonly SeparateBody Ceramic = new(null, 0.14, 0.14, 0.16);
    private static readonly SeparateBody CageBrass = new(null, 0.78, 0.63, 0.28);

    private const int MostElements = 100; // more would keep the CAD system busy for no gain

    private const string Estimated =
        "The balls or rollers and the cage are representative: their size and number are not in the catalogue.";

    /// <summary>Adds the insides to the rings in <paramref name="operations"/>. False (and nothing changed) when
    /// there is no honest way to fit them.</summary>
    private static bool AddInternals(
        CatalogueDetail detail, double ri, double ro, double h, List<RecipeOperation> operations, List<string> notes)
    {
        var section = detail.Bearing.Section;
        var chapter = CatalogueReader.Chapter(section);
        var work = operations.ToList();
        var fitted = (chapter, section) switch
        {
            (1, not "1.2") => Balls(detail, work, ri, ro, h, section == "1.6" ? 2 : 1, ElementSteel),
            (18, "18.1") or (18, "18.2") => Balls(detail, work, ri, ro, h, 1, ElementSteel),
            (20, "20.1") => Balls(detail, work, ri, ro, h, 1, ElementSteel),
            (21, "21.1") => Balls(detail, work, ri, ro, h, 1, Ceramic),
            (2, not "2.7") => Balls(detail, work, ri, ro, h, 1, ElementSteel),
            (3, _) => Balls(detail, work, ri, ro, h, section is "3.2" or "3.3" ? 2 : 1, ElementSteel),
            (4, "4.1") => SelfAligning(work, ri, ro, h, detail),
            (6, _) => Cylindrical(detail, work, ri, ro, h, ElementSteel),
            (20, "20.2") => Cylindrical(detail, work, ri, ro, h, ElementSteel),
            (21, "21.2") => Cylindrical(detail, work, ri, ro, h, Ceramic),
            (9, _) => SphericalRollers(detail, work, ri, ro, h),
            (10, _) => Toroidal(work, ri, ro, h),
            (8, "8.1") or (8, "8.2") => TaperedRollers(work, h),
            (5, _) => ThrustBalls(work, ri, ro),
            (7, "7.1") => NeedleCage(work, ri, ro, h),
            (7, "7.2") => Needles(detail, work, ri, ro, h, true),
            (7, "7.3") or (7, "7.4") => Needles(detail, work, ri, ro, h, false),
            (11, _) => ThrustRollers(detail, work, ri, ro, h),
            (12, _) => ThrustNeedles(detail, work, ri, ro, h),
            (13, _) => ThrustBarrels(work, h),
            (14, _) => Balls(detail, work, ri, ro, h, section == "14.2" ? 2 : 1, ElementSteel),
            (15, _) or (16, _) => RollerNeedles(detail, work),
            _ => false,
        };
        if (!fitted)
        {
            return false;
        }

        operations.Clear();
        operations.AddRange(work);
        notes.RemoveAll(n => n.Contains("cage", StringComparison.OrdinalIgnoreCase) && n.Contains("not modelled", StringComparison.Ordinal));
        notes.Add(Estimated);
        return true;
    }

    /// <summary>How far from the middle the insides may reach: clear of the seals, or just inside the faces.</summary>
    private static double Reach(List<RecipeOperation> operations, double h)
    {
        var seals = operations.OfType<RevolveProfile>()
            .Where(p => p.Name.StartsWith("Seal ", StringComparison.Ordinal) || p.Name.StartsWith("Shield ", StringComparison.Ordinal))
            .SelectMany(p => p.Points.Select(q => Math.Abs(q.Z)))
            .ToList();
        return seals.Count > 0 ? seals.Min() - 0.05 : h - Math.Max(0.1, 0.03 * h);
    }

    private static bool Sealed(List<RecipeOperation> operations) => operations.OfType<RevolveProfile>()
        .Any(p => p.Name.StartsWith("Seal ", StringComparison.Ordinal) || p.Name.StartsWith("Shield ", StringComparison.Ordinal));

    /// <summary>Radius of a spherical raceway that opens from the bore <paramref name="so"/> out to the faces,
    /// or to the seals.</summary>
    private static double RacewayRadius(List<RecipeOperation> operations, double so, double most, double h)
    {
        var half = Sealed(operations) ? Reach(operations, h) : h;
        return Math.Min(Math.Sqrt((so * so) + (half * half)), most);
    }

    private static int Around(double radius, double spacing) =>
        Math.Min(MostElements, (int)Math.Floor(2 * Math.PI * radius / spacing));

    private static void AddElements(
        List<RecipeOperation> operations, string name, string plural, RevolveProfile shape,
        double z, double r, double tilt, int count) =>
        operations.Add(new PatternedRevolve(plural, shape, z, r, tilt, count));

    private static void AddPockets(
        List<RecipeOperation> operations, string suffix, RevolveProfile shape, double z, double r, double tilt, int count, CageBand band) =>
        operations.Add(new PatternedRevolve($"Cage Pockets{suffix}",
            new RevolveProfile($"Cage Pocket{suffix}", shape.Points, true, shape.Arcs), z, r, tilt, count, band));

    private static RevolveProfile Sphere(string name, double r, SeparateBody? body)
    {
        var half = r * Math.Sqrt(0.5);
        return new RevolveProfile(name, [new(-r, 0), new(r, 0), new(0, r)],
            Arcs: [new(1, new(half, half)), new(2, new(-half, half))], Body: body);
    }

    private static RevolveProfile Cylinder(string name, double length, double r, SeparateBody? body) =>
        new(name, [new(-length / 2, 0), new(length / 2, 0), new(length / 2, r), new(-length / 2, r)], Body: body);

    /// <summary>A barrel: its generatrix an arc of the radius given, widest in the middle.</summary>
    private static RevolveProfile Barrel(string name, double length, double r, double curve, SeparateBody body)
    {
        var end = Math.Sqrt((curve * curve) - (length * length / 4)) - (curve - r);
        return new RevolveProfile(name, [new(-length / 2, 0), new(length / 2, 0), new(length / 2, end), new(-length / 2, end)],
            Arcs: [new(2, new(0, r))], Body: body);
    }

    /// <summary>A ring face with a raceway groove at each of the places given. Where the face's diameter (the
    /// catalogue's, taken at the side faces) doesn't reach the balls, the ring steps to meet them between the
    /// side faces. Contact is the radius the balls touch; inwards says the ring is the one inside them.</summary>
    private static RevolveProfile? BallRaceway(
        RevolveProfile ring, double at, double contact, double rb, bool inner, double[] centres, double h, double reach)
    {
        var least = 0.12 * rb;
        var land = inner ? Math.Max(at, contact + least) : Math.Min(at, contact - least);
        var depth = Math.Abs(land - contact);
        var groove = 1.04 * rb;
        if (!(depth > 0 && depth < rb))
        {
            return null;
        }

        var half = Math.Sqrt((groove * groove) - Math.Pow(groove - depth, 2));
        var edge = centres.Max(z => Math.Abs(z)) + half + (0.05 * rb);
        if ((centres.Length > 1 && half >= centres.Max()) || edge >= Math.Min(h - 0.02, reach))
        {
            return null;
        }

        if (Math.Abs(land - at) < 1e-9)
        {
            RevolveProfile? cut = ring;
            foreach (var z in centres)
            {
                cut = cut is null ? null : RoundGroove(cut, true, at, z - half, z + half, contact);
            }

            return cut;
        }

        List<ProfilePoint> path = [new(-h, at), new(-edge, at), new(-edge, land)];
        var arcs = new List<(int, ProfilePoint)>();
        foreach (var z in centres.Order())
        {
            arcs.Add((path.Count, new(z, contact)));
            path.Add(new(z - half, land));
            path.Add(new(z + half, land));
        }

        path.AddRange([new(edge, land), new(edge, at), new(h, at)]);
        return Reface(ring, at, h, path, arcs);
    }

    /// <summary>One or two rows of balls in grooved rings, in a ring cage.</summary>
    private static bool Balls(
        CatalogueDetail detail, List<RecipeOperation> operations, double ri, double ro, double h, int rows, SeparateBody body)
    {
        if (Body(operations, "Inner Ring") is not { } inner || Body(operations, "Outer Ring") is not { } outer)
        {
            return false;
        }

        // The two faces that look at each other: the inner ring's outside and the outer ring's bore
        var (si, so) = (inner.Points.Max(p => p.R), outer.Points.Min(p => p.R));
        var gap = so - si;
        var width = 2 * h;
        var limit = Reach(operations, h);
        var roller = CatalogueReader.Chapter(detail.Bearing.Section) is 14;
        var dw = new[]
        {
            (roller ? 1.6 : 1.25) * gap,
            0.62 * (ro - ri),
            rows == 2 ? 0.36 * width : limit / 0.62,
        }.Min();
        var zc = rows == 2 ? Math.Max(0.6 * dw, 0.22 * width) : 0;
        dw = Math.Min(dw, (limit - zc) / 0.62);
        var rp = (si + so) / 2;
        dw = Math.Min(dw, 1.7 * Math.Min(rp - ri, ro - rp));
        var rb = dw / 2;
        if (!(gap > 0 && dw > 0.3))
        {
            return false;
        }

        double[] centres = rows == 2 ? [-zc, zc] : [0];
        if (BallRaceway(inner, si, rp - rb, rb, true, centres, h, limit) is not { } innerRing
            || BallRaceway(outer, so, rp + rb, rb, false, centres, h, limit) is not { } outerRing)
        {
            return false;
        }

        var count = Around(rp, (rows == 2 ? 1.25 : 1.5) * dw);
        if (count < 3)
        {
            return false;
        }

        Swap(operations, inner, innerRing);
        Swap(operations, outer, outerRing);
        var thick = Math.Min(Math.Max(0.14 * dw, Math.Min(0.3, 0.5 * gap)), 0.7 * gap);
        var band = new CageBand(-zc - (0.6 * dw), zc + (0.6 * dw), rp - (thick / 2), rp + (thick / 2));
        operations.Add(band.Profile("Cage", CageBrass));
        var rowsAt = rows == 2 ? new[] { (" A", -zc), (" B", zc) } : [("", 0.0)];
        foreach (var (suffix, z) in rowsAt)
        {
            AddPockets(operations, suffix, Sphere("Pocket", 1.03 * rb, null), z, rp, 0, count, band);
        }

        foreach (var (suffix, z) in rowsAt)
        {
            AddElements(operations, $"Ball{suffix}", $"Balls{suffix}", Sphere($"Ball{suffix}", rb, body), z, rp, 0, count);
        }

        return true;
    }

    /// <summary>Two rows of balls running on one spherical raceway in the outer ring.</summary>
    private static bool SelfAligning(List<RecipeOperation> operations, double ri, double ro, double h, CatalogueDetail detail)
    {
        if (Body(operations, "Inner Ring") is not { } inner || Body(operations, "Outer Ring") is not { } outer)
        {
            return false;
        }

        var (si, so) = (inner.Points.Max(p => p.R), outer.Points.Min(p => p.R));
        var limit = Reach(operations, h);
        var sphere = RacewayRadius(operations, so, ro - (0.1 * (ro - ri)), h);
        var dw = Math.Min(1.1 * (sphere - si), 0.46 * 2 * h);
        var angle = Math.Atan((Ratio(detail, "e") ?? 0.3) / 1.5) / 2;
        var zc = Math.Max(0.53 * dw, (sphere - (dw / 2)) * Math.Sin(angle));
        dw = Math.Min(dw, (limit - zc) / 0.53);
        var rb = dw / 2;
        var centre = sphere - rb;
        var rp = Math.Sqrt((centre * centre) - (zc * zc));
        if (!(dw > 0.3 && sphere > so && rp - rb > ri)
            || BallRaceway(inner, si, rp - rb, rb, true, [-zc, zc], h, limit) is not { } second
            || SphereRaceway(outer, so, sphere, h) is not { } raceway)
        {
            return false;
        }

        var count = Around(rp, 1.35 * dw);
        if (count < 3)
        {
            return false;
        }

        Swap(operations, inner, second);
        Swap(operations, outer, raceway);
        var end = Math.Min(zc + (0.6 * dw), limit);
        var band = new CageBand(-end, end, rp - (0.07 * dw), rp + (0.07 * dw));
        operations.Add(band.Profile("Cage", CageBrass));
        AddPockets(operations, " A", Sphere("Pocket", 1.03 * rb, null), -zc, rp, 0, count, band);
        AddPockets(operations, " B", Sphere("Pocket", 1.03 * rb, null), zc, rp, 0, count, band);
        AddElements(operations, "Ball A", "Balls A", Sphere("Ball A", rb, ElementSteel), -zc, rp, 0, count);
        AddElements(operations, "Ball B", "Balls B", Sphere("Ball B", rb, ElementSteel), zc, rp, 0, count);
        return true;
    }

    /// <summary>Cylindrical rollers. Which ring has the flanges follows from the designation: NU the outer, N the
    /// inner, NJ one on the inner besides, NUP and the full complement designs both.</summary>
    private static bool Cylindrical(
        CatalogueDetail detail, List<RecipeOperation> operations, double ri, double ro, double h, SeparateBody body)
    {
        if (Body(operations, "Inner Ring") is not { } inner || Body(operations, "Outer Ring") is not { } outer)
        {
            return false;
        }

        var prefix = new string([.. detail.Bearing.Designation.TakeWhile(char.IsLetter)]);
        var (plainInner, plainOuter) = (prefix == "NU", prefix == "N");
        var (si, so) = (inner.Points.Max(p => p.R), outer.Points.Min(p => p.R));
        var both = Figure(detail, "F,E") ?? Figure(detail, "E,F");
        // One column serves for F and E: a diameter beyond the middle of the section is E
        var outside = both > ri + ro;
        var under = (Figure(detail, "F") ?? (outside ? null : both)) / 2;
        var over = (Figure(detail, "E") ?? (outside ? both : null)) / 2;
        var usual = 0.5 * (ro - ri);

        // A ring without flanges is its own raceway
        if (plainInner)
        {
            under = si;
        }

        if (plainOuter)
        {
            over = so;
        }

        var rf = under ?? (over - usual) ?? ((si + so) / 2) - (usual / 2);
        var re = over ?? (rf + usual);
        var dw = re - rf;
        var rp = (rf + re) / 2;
        if (!(dw > 0.3 && rf > ri + (0.05 * (ro - ri)) && re < ro - (0.05 * (ro - ri))))
        {
            return false;
        }

        var rows = detail.Bearing.Section is "6.4" or "6.5" ? 2 : 1;
        var full = detail.Bearing.Section is "6.3" or "6.4" or "6.5";
        var width = 2 * h;
        var limit = Reach(operations, h);
        var length = rows == 2
            ? Math.Min(1.1 * dw, 0.34 * width)
            : new[] { Math.Max(dw, 0.55 * width), 0.7 * width, 1.7 * dw }.Min();
        var zc = rows == 2 ? Math.Max((length / 2) + (0.06 * dw), 0.2 * width) : 0;
        length = Math.Min(length, 2 * (limit - zc - (0.05 * dw)));
        var floor = zc + (length / 2) + (0.02 * dw);
        if (!(length > 0.4 * dw && floor < h - 0.02))
        {
            return false;
        }

        var (innerRing, outerRing) = (inner, outer);
        if (si > rf + 0.02)
        {
            var from = prefix == "NJ" ? -h : -floor;
            if (SquareGroove(innerRing, si, from, floor, rf) is not { } cut)
            {
                return false;
            }

            innerRing = cut;
        }

        if (so < re - 0.02)
        {
            if (SquareGroove(outerRing, so, -floor, floor, re) is not { } cut)
            {
                return false;
            }

            outerRing = cut;
        }

        var count = Around(rp, (full ? 1.04 : 1.3) * dw);
        if (count < 3)
        {
            return false;
        }

        Swap(operations, inner, innerRing);
        Swap(operations, outer, outerRing);
        var rowsAt = rows == 2 ? new[] { (" A", -zc), (" B", zc) } : [("", 0.0)];
        // Between the flanges where they are: without room for one there is none
        var clear = Math.Min(rp - Math.Max(si, rf), Math.Min(so, re) - rp);
        if (!full && clear > 0.05)
        {
            var thick = Math.Min(0.25 * dw, 1.6 * clear);
            var end = Math.Min(zc + (length / 2) + (0.25 * dw), limit);
            var band = new CageBand(-end, end, rp - (thick / 2), rp + (thick / 2));
            operations.Add(band.Profile("Cage", CageBrass));
            foreach (var (suffix, z) in rowsAt)
            {
                AddPockets(operations, suffix, Cylinder("Pocket", length + (0.04 * dw), 0.515 * dw, null), z, rp, 0, count, band);
            }
        }

        foreach (var (suffix, z) in rowsAt)
        {
            AddElements(operations, $"Cylinder Roller{suffix}", $"Cylinder Rollers{suffix}",
                Cylinder($"Cylinder Roller{suffix}", length, dw / 2, body), z, rp, 0, count);
        }

        return true;
    }

    /// <summary>Two rows of barrel rollers on the outer ring's spherical raceway, leaning at the contact angle.</summary>
    private static bool SphericalRollers(
        CatalogueDetail detail, List<RecipeOperation> operations, double ri, double ro, double h)
    {
        if (Body(operations, "Inner Ring") is not { } inner || Body(operations, "Outer Ring") is not { } outer)
        {
            return false;
        }

        var (si, so) = (inner.Points.Max(p => p.R), outer.Points.Min(p => p.R));
        var sphere = RacewayRadius(operations, so, ro - (0.1 * (ro - ri)), h);
        var reachOfSphere = Math.Min(h, Math.Sqrt(Math.Max(0, (sphere * sphere) - (so * so))));
        var dw = Math.Min(0.54 * (ro - ri), 1.1 * (sphere - si));
        var centre = sphere - (dw / 2);
        var limit = Reach(operations, h);
        var zc = Math.Max(centre * Math.Sin(Math.Atan((Ratio(detail, "e") ?? 0.3) / 1.5)), 0.42 * dw);
        var angle = Math.Asin(Math.Min(0.5, zc / centre));
        zc = centre * Math.Sin(angle);
        var (sin, cos) = Math.SinCos(angle);
        var rp = centre * cos;
        var radius = 0.515 * dw; // the pocket's

        // Neither row's pockets may cross the middle, nor reach past the faces
        var half = Math.Min(0.5 * dw, Math.Min(zc - (radius * sin) - 0.05, Math.Min(limit, reachOfSphere) - zc - (radius * sin)) / cos);
        var length = 2 * half;
        if (!(dw > 0.3 && length > 0.45 * dw && sphere > so))
        {
            return false;
        }

        // The inner ring's raceways follow the barrels' inner side: arcs of the same radius, a rib between them.
        // Where seals sit on the ring, the raceways stop short of them
        var sealed_ = Sealed(operations);
        var land = sealed_ ? limit : h;
        var (cz, cr) = (((2 * sphere) - dw) * sin, ((2 * sphere) - dw) * cos);
        double Raceway(double z) => cr - Math.Sqrt((sphere * sphere) - Math.Pow(Math.Abs(z) - cz, 2));
        var rib = Math.Min(0.04 * dw, 0.3 * zc);
        var (atRib, atEdge, mid) = (Raceway(rib), Raceway(land), (land + rib) / 2);
        List<ProfilePoint> path = [new(-land, atEdge), new(-rib, atRib), new(rib, atRib), new(land, atEdge)];
        List<(int, ProfilePoint)> arcs = [(0, new(-mid, Raceway(mid))), (2, new(mid, Raceway(mid)))];
        if (sealed_)
        {
            path = [new(-h, si), new(-land, si), .. path, new(land, si), new(h, si)];
            arcs = [(2, new(-mid, Raceway(mid))), (4, new(mid, Raceway(mid)))];
        }

        if (!(atEdge > ri + (0.05 * (ro - ri)) && atRib < rp && Raceway(mid) > ri)
            || Reface(inner, si, h, path, arcs) is not { } replaced
            || SphereRaceway(outer, so, sphere, h) is not { } raceway)
        {
            return false;
        }

        var count = Around(rp, 1.2 * dw);
        if (count < 3)
        {
            return false;
        }

        Swap(operations, inner, replaced);
        Swap(operations, outer, raceway);

        var end = Math.Min(zc + (half * cos) + (0.15 * dw), limit);
        var band = new CageBand(-end, end, rp - (0.08 * dw), rp + (0.08 * dw));
        operations.Add(band.Profile("Cage", CageBrass));
        var rows = new[] { (" A", -zc, angle), (" B", zc, -angle) };
        foreach (var (suffix, z, lean) in rows)
        {
            AddPockets(operations, suffix, Cylinder("Pocket", length + 0.01, radius, null), z, rp, lean * 180 / Math.PI, count, band);
        }

        foreach (var (suffix, z, lean) in rows)
        {
            AddElements(operations, $"Barrel Roller{suffix}", $"Barrel Rollers{suffix}",
                Barrel($"Barrel Roller{suffix}", length, dw / 2, sphere, ElementSteel), z, rp, lean * 180 / Math.PI, count);
        }

        return true;
    }

    /// <summary>The outer ring's bore opened into a sphere about the middle of the bearing, from face to face
    /// where the bore is wide enough for that.</summary>
    private static RevolveProfile? SphereRaceway(RevolveProfile outer, double so, double sphere, double h)
    {
        var half = Math.Sqrt(Math.Max(0, (sphere * sphere) - (so * so)));
        if (half < h - 1e-6)
        {
            return RoundGroove(outer, true, so, -half, half, sphere);
        }

        return Side(outer, true, so, -h, h) is not { } face ? null : new RevolveProfile(outer.Name, outer.Points,
            Arcs: [.. outer.Arcs ?? [], new ProfileArc(face, new(0, sphere))], Body: outer.Body);
    }

    /// <summary>A CARB bearing: one row of long, slightly barrelled rollers.</summary>
    private static bool Toroidal(List<RecipeOperation> operations, double ri, double ro, double h)
    {
        if (Body(operations, "Inner Ring") is not { } inner || Body(operations, "Outer Ring") is not { } outer)
        {
            return false;
        }

        var (si, so) = (inner.Points.Max(p => p.R), outer.Points.Min(p => p.R));
        var gap = so - si;
        var rp = (si + so) / 2;
        var dw = Math.Min(Math.Max(0.54 * (ro - ri), 1.15 * gap), 1.7 * Math.Min(rp - ri, ro - rp));
        var limit = Reach(operations, h);
        var length = Math.Min(1.44 * h, 2 * (limit - (0.05 * dw)));
        var groove = Math.Min((length / 2) + (0.04 * h), 0.95 * h);
        var depth = (dw - gap) / 2;
        var count = Around(rp, 1.15 * dw);
        if (!(dw > 0.3 && depth > 0.02 && length > 0.6 * dw && count >= 3))
        {
            return false;
        }

        var curve = ((groove * groove) + (depth * depth)) / (2 * depth);
        if (RoundGroove(inner, true, si, -groove, groove, rp - (dw / 2)) is not { } cutInner
            || RoundGroove(outer, true, so, -groove, groove, rp + (dw / 2)) is not { } cutOuter)
        {
            return false;
        }

        Swap(operations, inner, cutInner);
        Swap(operations, outer, cutOuter);
        var end = Math.Min((length / 2) + (0.18 * dw), limit);
        var thick = Math.Min(0.16 * dw, 0.8 * gap);
        var band = new CageBand(-end, end, rp - (thick / 2), rp + (thick / 2));
        operations.Add(band.Profile("Cage", CageBrass));
        AddPockets(operations, "", Cylinder("Pocket", length + (0.03 * dw), 0.515 * dw, null), 0, rp, 0, count, band);
        AddElements(operations, "Barrel Roller", "Barrel Rollers",
            Barrel("Barrel Roller", length, dw / 2, curve, ElementSteel), 0, rp, 0, count);
        return true;
    }

    private static bool TaperedRollers(List<RecipeOperation> operations, double h)
    {
        if (Body(operations, "Cone") is not { } cone || Body(operations, "Cup") is not { } cup)
        {
            return false;
        }

        // The raceways are the two slanted lines the shape was drawn with: the cone's third side, the cup's first
        var (low, high) = (cone.Points[2], cone.Points[3]);
        return Conical(operations, (low, high), (cup.Points[0], cup.Points[1]), h, "Taper Roller");
    }

    private static bool ThrustBarrels(List<RecipeOperation> operations, double h)
    {
        if (Body(operations, "Shaft Washer") is not { } shaft || Body(operations, "Housing Washer") is not { } housing)
        {
            return false;
        }

        return Conical(operations, (shaft.Points[3], shaft.Points[4]), (housing.Points[^1], housing.Points[0]), h, "Taper Roller");
    }

    /// <summary>Tapered rollers lying between two raceway lines: the roller is the cone that touches both, its
    /// axis on the line half way between them.</summary>
    private static bool Conical(
        List<RecipeOperation> operations, (ProfilePoint From, ProfilePoint To) a, (ProfilePoint From, ProfilePoint To) b,
        double h, string name)
    {
        var (az, ar) = (a.To.Z - a.From.Z, a.To.R - a.From.R);
        var (bz, br) = (b.To.Z - b.From.Z, b.To.R - b.From.R);
        var cross = (az * br) - (ar * bz);
        if (Math.Abs(cross) < 1e-9)
        {
            return false;
        }

        var along = (((b.From.Z - a.From.Z) * br) - ((b.From.R - a.From.R) * bz)) / cross;
        var apex = new ProfilePoint(a.From.Z + (along * az), a.From.R + (along * ar));

        // Each line as a direction from the apex, and how far along it the raceway runs
        (double Z, double R, double Near, double Far) FromApex(ProfilePoint p, ProfilePoint q)
        {
            var (z, r) = (((p.Z + q.Z) / 2) - apex.Z, ((p.R + q.R) / 2) - apex.R);
            var length = Math.Sqrt((z * z) + (r * r));
            (z, r) = (z / length, r / length);
            var (t, u) = (((p.Z - apex.Z) * z) + ((p.R - apex.R) * r), ((q.Z - apex.Z) * z) + ((q.R - apex.R) * r));
            return (z, r, Math.Min(t, u), Math.Max(t, u));
        }

        var one = FromApex(a.From, a.To);
        var two = FromApex(b.From, b.To);
        var (dz, dr) = (one.Z + two.Z, one.R + two.R);
        var norm = Math.Sqrt((dz * dz) + (dr * dr));
        var between = Math.Acos(Math.Clamp((one.Z * two.Z) + (one.R * two.R), -1, 1)) / 2;
        var (near, far) = (Math.Max(one.Near, two.Near), Math.Min(one.Far, two.Far));
        if (!(norm > 0.1 && far > near && between is > 0.01 and < 0.6))
        {
            return false;
        }

        (dz, dr) = (dz / norm, dr / norm);
        var margin = 0.1 * (far - near);
        var (start, stop) = ((near + margin) * Math.Cos(between), (far - margin) * Math.Cos(between));
        var (small, large) = (start * Math.Tan(between), stop * Math.Tan(between));
        var (middle, half) = ((start + stop) / 2, (stop - start) / 2);
        var centre = new ProfilePoint(apex.Z + (middle * dz), apex.R + (middle * dr));
        var mean = small + large;
        var tilt = Math.Atan2(dr, dz);
        // How many fit is settled by whichever end is tighter
        var count = new[] { (-half, small), (half, large) }.Min(end =>
        {
            var from = centre.R + (end.Item1 * dr);
            return from > 1.1 * end.Item2 ? Math.Min(MostElements, (int)Math.Floor(Math.PI / Math.Asin(1.1 * end.Item2 / from))) : 0;
        });
        if (!(small > 0.15 && centre.R > large && count >= 3))
        {
            return false;
        }

        // A leaning axis is the same line read either way: keep it pointing along +Z, so a cage can lean with it
        var flip = Math.Cos(tilt) < 0;
        if (flip)
        {
            tilt -= Math.Sign(tilt) * Math.PI;
            (small, large) = (large, small);
        }

        RevolveProfile Frustum(string what, double grow, double longer, SeparateBody? body)
        {
            var reach = half + longer;
            var slope = (large - small) / (2 * half);
            return new(what,
                [new(-reach, 0), new(reach, 0), new(reach, (large + (slope * longer)) * grow), new(-reach, (small - (slope * longer)) * grow)],
                Body: body);
        }

        var lean = Math.Tan(tilt);
        var thick = 0.2 * mean;
        var span = (half * Math.Abs(Math.Cos(tilt))) + (0.12 * mean);
        var band = new CageBand(
            Math.Max(-h, centre.Z - span), Math.Min(h, centre.Z + span),
            centre.R - (lean * centre.Z) - (thick / 2), centre.R - (lean * centre.Z) + (thick / 2), lean);
        operations.Add(band.Profile("Cage", CageBrass));
        AddPockets(operations, "", Frustum("Pocket", 1.03, 0.02 * mean, null), centre.Z, centre.R, tilt * 180 / Math.PI, count, band);
        AddElements(operations, name, name + "s", Frustum(name, 1, 0, ElementSteel), centre.Z, centre.R, tilt * 180 / Math.PI, count);
        return true;
    }

    /// <summary>Balls running in grooves in the faces of the washers, in a flat cage: one set, or one each side of
    /// a double direction bearing's middle washer.</summary>
    private static bool ThrustBalls(List<RecipeOperation> operations, double ri, double ro)
    {
        if (Body(operations, "Shaft Washer") is not { } shaft)
        {
            return false;
        }

        var housings = operations.OfType<RevolveProfile>()
            .Where(p => p.Name.StartsWith("Housing Washer", StringComparison.Ordinal)).ToList();
        var sets = new List<(RevolveProfile Housing, double From, double To, double Side, string Suffix)>();
        foreach (var housing in housings)
        {
            var side = housing.Points.Average(p => p.Z) > shaft.Points.Average(p => p.Z) ? 1 : -1;
            // The faces that look at each other across the balls
            var from = side > 0 ? shaft.Points.Max(p => p.Z) : shaft.Points.Min(p => p.Z);
            var to = side > 0 ? housing.Points.Min(p => p.Z) : housing.Points.Max(p => p.Z);
            sets.Add((housing, from, to, side, housings.Count > 1 ? (side > 0 ? " B" : " A") : ""));
        }

        var shaftRing = shaft;
        var made = new List<RecipeOperation>();
        var elements = new List<RecipeOperation>();
        var grooved = new List<(RevolveProfile Old, RevolveProfile New)>();
        // Midway across what the washers have in common
        var rp = (Math.Max(ri, housings.Max(p => p.Points.Min(q => q.R))) + Math.Min(ro, shaft.Points.Max(q => q.R))) / 2;
        foreach (var set in sets)
        {
            var space = Math.Abs(set.To - set.From);

            // How far a groove can reach from the pitch circle and stay on both faces
            var (low, high) = (Math.Max(ri, set.Housing.Points.Min(p => p.R)), Math.Min(ro, shaft.Points.Max(p => p.R)));
            var room = Math.Min(rp - low, high - rp) - 0.05;
            var dw = new[] { space / 0.64, 0.6 * (ro - ri), 1.96 * Math.Sqrt((room * room) + (space * space / 4)) }.Min();
            var (rb, middle) = (dw / 2, (set.From + set.To) / 2);
            var depth = rb - (space / 2);
            var count = Around(rp, 1.5 * dw);
            if (!(dw > 0.3 && depth > 0.02 && count >= 3))
            {
                return false;
            }

            var groove = 1.04 * rb;
            var half = Math.Min(room, Math.Sqrt((groove * groove) - Math.Pow(groove - depth, 2)));
            if (RoundGroove(shaftRing, false, set.From, rp - half, rp + half, middle - (set.Side * rb)) is not { } cutShaft
                || RoundGroove(set.Housing, false, set.To, rp - half, rp + half, middle + (set.Side * rb)) is not { } cutHousing)
            {
                return false;
            }

            shaftRing = cutShaft;
            grooved.Add((set.Housing, cutHousing));
            var band = new CageBand(middle - (0.12 * dw), middle + (0.12 * dw),
                Math.Max(ri + (0.04 * (ro - ri)), rp - (0.68 * dw)), Math.Min(ro - (0.04 * (ro - ri)), rp + (0.68 * dw)));
            made.Add(band.Profile("Cage" + set.Suffix, CageBrass));
            AddPockets(made, set.Suffix, Sphere("Pocket", 1.03 * rb, null), middle, rp, 0, count, band);
            AddElements(elements, "Ball" + set.Suffix, "Balls" + set.Suffix,
                Sphere("Ball" + set.Suffix, rb, ElementSteel), middle, rp, 0, count);
        }

        if (made.Count == 0)
        {
            return false;
        }

        Swap(operations, shaft, shaftRing);
        foreach (var (old, replacement) in grooved)
        {
            Swap(operations, old, replacement);
        }

        operations.AddRange(made);
        operations.AddRange(elements);
        return true;
    }

    /// <summary>Cylindrical rollers lying outwards from the axis between two flat washers: their diameter is the
    /// gap the washers leave.</summary>
    private static bool ThrustRollers(
        CatalogueDetail detail, List<RecipeOperation> operations, double ri, double ro, double h)
    {
        if (Figure(detail, "B") is not { } washer)
        {
            return false;
        }

        var dw = (2 * h) - (2 * washer);
        var (from, to) = ((Figure(detail, "Ea") / 2) ?? ri + (0.1 * (ro - ri)), (Figure(detail, "Eb") / 2) ?? ro - (0.1 * (ro - ri)));
        var rp = (from + to) / 2;
        var length = Math.Min(dw, 0.85 * (to - from));
        var count = Around(rp - (length / 2), 1.2 * dw);
        if (!(dw > 0.3 && length > 0.5 * dw && rp - (length / 2) > ri && rp + (length / 2) < ro && count >= 3))
        {
            return false;
        }

        var band = new CageBand(-0.25 * dw, 0.25 * dw,
            Math.Max(ri + 0.1, rp - (length / 2) - (0.2 * dw)), Math.Min(ro - 0.1, rp + (length / 2) + (0.2 * dw)));
        operations.Add(band.Profile("Cage", CageBrass));
        AddPockets(operations, "", Cylinder("Pocket", length + (0.03 * dw), 0.515 * dw, null), 0, rp, 90, count, band);
        AddElements(operations, "Cylinder Roller", "Cylinder Rollers",
            Cylinder("Cylinder Roller", length, dw / 2, ElementSteel), 0, rp, 90, count);
        return true;
    }

    /// <summary>A needle roller and cage thrust assembly: needles lying outwards from the axis in a flat cage; the
    /// needle diameter is Dw, the cage is as thick as the assembly (B).</summary>
    private static bool ThrustNeedles(
        CatalogueDetail detail, List<RecipeOperation> operations, double ri, double ro, double h)
    {
        // The flanged type's table gives no needle diameter: three quarters of the thickness
        var dw = Figure(detail, "Dw") ?? (1.5 * h);
        var (from, to) = ((Figure(detail, "Ea min") / 2) ?? ri + (0.1 * (ro - ri)), (Figure(detail, "Eb max") / 2) ?? ro - (0.1 * (ro - ri)));
        var rp = (from + to) / 2;
        var length = 0.9 * (to - from);
        var count = Around(rp - (length / 2), 1.3 * dw);
        if (!(dw > 0.3 && dw < 2 * h && length > 1.2 * dw && rp - (length / 2) > ri && rp + (length / 2) < ro && count >= 3))
        {
            return false;
        }

        if (Body(operations, "Bearing Envelope") is { } envelope)
        {
            operations.Remove(envelope);
        }

        // Thinner than a needle, so the pockets cut through; the cage fills the bore to the outside, as the assembly does
        var half = Math.Min(h, 0.45 * dw);
        var band = new CageBand(-half, half, ri, ro);
        operations.Add(band.Profile("Cage", CageBrass));
        AddPockets(operations, "", Cylinder("Pocket", length + (0.03 * dw), 0.515 * dw, null), 0, rp, 90, count, band);
        AddElements(operations, "Needle", "Needles", Cylinder("Needle", length, dw / 2, ElementSteel), 0, rp, 90, count);
        return true;
    }

    /// <summary>A needle roller and cage assembly: the needles fill it from Fw to Ew.</summary>
    private static bool NeedleCage(List<RecipeOperation> operations, double ri, double ro, double h)
    {
        var dw = ro - ri;
        var rp = (ri + ro) / 2;
        var length = 1.6 * h;
        var count = Around(rp, 1.25 * dw);
        if (!(dw > 0.3 && dw < 0.8 * rp && length > dw && count >= 3))
        {
            return false;
        }

        var envelope = Body(operations, "Bearing Envelope");
        if (envelope is not null)
        {
            operations.Remove(envelope);
        }

        var band = new CageBand(-h, h, rp - (0.22 * dw), rp + (0.22 * dw));
        operations.Add(band.Profile("Cage", CageBrass));
        AddPockets(operations, "", Cylinder("Pocket", length + (0.02 * dw), 0.515 * dw, null), 0, rp, 0, count, band);
        AddElements(operations, "Needle", "Needles", Cylinder("Needle", length, dw / 2, ElementSteel), 0, rp, 0, count);
        return true;
    }

    private static bool Needles(
        CatalogueDetail detail, List<RecipeOperation> operations, double ri, double ro, double h, bool drawnCup)
    {
        var (under, over, lip) = NeedleSizes(detail, ri, ro, h, drawnCup);
        var dw = over - under;
        var rp = under + (dw / 2);
        var inside = h - lip;
        var length = 2 * inside * 0.94;
        var count = Around(rp, 1.15 * dw);
        if (!(dw > 0.3 && dw < 0.8 * rp && length > dw && count >= 3))
        {
            return false;
        }

        var end = inside * 0.985;
        var band = new CageBand(-end, end, rp - (0.1 * dw), rp + (0.1 * dw));
        operations.Add(band.Profile("Cage", CageBrass));
        AddPockets(operations, "", Cylinder("Pocket", length + (0.01 * inside), 0.515 * dw, null), 0, rp, 0, count, band);
        AddElements(operations, "Needle", "Needles", Cylinder("Needle", length, dw / 2, ElementSteel), 0, rp, 0, count);
        return true;
    }

    /// <summary>The needles of a support roller or cam follower, between the two parts it is made of.</summary>
    private static bool RollerNeedles(CatalogueDetail detail, List<RecipeOperation> operations)
    {
        var follower = CatalogueReader.Chapter(detail.Bearing.Section) == 16;
        if (Body(operations, follower ? "Stud" : "Inner Ring") is not { } inner
            || Body(operations, follower ? "Roller" : "Outer Ring") is not { } outer
            || Figure(detail, "C") is not { } c)
        {
            return false;
        }

        var ri = (Figure(detail, "d") ?? 0) / 2;
        var ro = (Figure(detail, "D") ?? 0) / 2;
        // The stud's seat for the roller is its bore; its head and collar are wider
        var si = follower ? ri : inner.Points.Max(p => p.R);
        var so = outer.Points.Min(p => p.R);
        var (rf, re) = (si, so);
        if (so - si < 0.1 * (ro - ri))
        {
            var wanted = 0.22 * (ro - ri);
            rf = si - ((wanted - (so - si)) / 2);
            re = rf + wanted;
        }

        var dw = re - rf;
        var rp = (rf + re) / 2;
        var limit = Math.Min(Reach(operations, c / 2), c / 2);
        var length = Math.Min(0.72 * c, 2 * (limit - (0.02 * c)));
        var count = Around(rp, 1.15 * dw);
        if (!(dw > 0.3 && rf > 0 && re < ro && length > dw && count >= 3))
        {
            return false;
        }

        var floor = (length / 2) + (0.02 * dw);
        if (rf < si - 0.02)
        {
            if (SquareGroove(inner, si, -floor, floor, rf) is not { } cut)
            {
                return false;
            }

            Swap(operations, inner, cut);
        }

        if (re > so + 0.02)
        {
            if (SquareGroove(outer, so, -floor, floor, re) is not { } cut)
            {
                return false;
            }

            Swap(operations, outer, cut);
        }

        AddElements(operations, "Needle", "Needles", Cylinder("Needle", length, dw / 2, ElementSteel), 0, rp, 0, count);
        return true;
    }

    /// <summary>A figure with no unit, like the calculation factor e.</summary>
    private static double? Ratio(CatalogueDetail detail, string symbol) =>
        TableReader.Number(detail.Figures.FirstOrDefault(f => f.Symbol == symbol)?.Value) is > 0 and < 2 and var v ? v : null;
}
