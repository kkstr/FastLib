namespace FastenerStudio.Core.Profiles;

/// <summary>A polygon corner; R = radius of the tangent arc there (0 = sharp).</summary>
public readonly record struct Corner(double X, double Y, double R);

/// <summary>
/// One closed loop of a profile: a circle, or a polygon with corner arcs. The first solid loop is the
/// outside, every other solid loop is a hole. Construction loops are drawn but aren't material (the duct
/// wall inside insulation).
/// </summary>
public sealed record OutlineLoop(IReadOnlyList<Corner>? Corners, double Radius = 0, double CentreX = 0, double CentreY = 0,
    bool Construction = false)
{
    public bool IsCircle => Corners is null;
}

public enum ShearCentreKind
{
    /// <summary>Not worked out for this shape.</summary>
    Unknown = -1,
    AtCentroid = 0,
    Given = 1,
}

/// <summary>A profile's loops, centred on the middle of their bounding box (the sketch origin).</summary>
public sealed record ProfileOutline(IReadOnlyList<OutlineLoop> Loops, ShearCentreKind ShearKind, double ShearX, double ShearY);

/// <summary>Shape outlines (mm), a port of the macro's RawLoops / TSlotLoops / Loops.</summary>
public static class ProfileShapes
{
    /// <summary>Value names per shape, in catalogue order. Empty = not a shape.</summary>
    public static IReadOnlyList<string> Keys(string shape) => shape switch
    {
        "CHS" => ["OD", "t"],
        "DUCTC" => ["OD", "t", "ins"],
        "RHS" => ["B", "H", "t", "ro", "ri"],
        "I" => ["d", "bf", "tf", "tw", "r1"],
        "IT" or "C" => ["d", "bf", "tf", "tw", "r1", "r2", "slope"],
        "T" => ["d", "bf", "tf", "tw", "r1"],
        "L" => ["a", "b", "t", "r1", "r2"],
        "LCF" => ["a", "b", "t", "ri"],
        "CCF" => ["d", "bf", "t", "ri"],
        "LC" => ["D", "B", "L", "t", "ri"],
        "LZ" => ["D", "E", "F", "L", "t", "ri"],
        "STRUT" or "STRUT2" => ["W", "H", "t", "slot", "lip", "ri"],
        "TSLOT" => ["W", "H", "mod", "slot", "lip", "uw", "sd", "bore", "r"],
        "FLAT" => ["b", "t"],
        "RBAR" => ["d"],
        "SBAR" => ["a"],
        "TIMBER" => ["b", "d", "r"],
        "DUCTR" => ["W", "H", "t", "ri", "ins"],
        "DUCTO" => ["W", "H", "t", "ins"],
        _ => [],
    };

    public static string KeyLabel(string shape, string key) => key switch
    {
        "OD" => "Outside diameter",
        "t" => shape is "FLAT" or "L" or "LCF" or "CCF" or "LC" or "LZ" or "STRUT" or "STRUT2" ? "Thickness t" : "Wall thickness t",
        "B" => shape == "LC" ? "Flange width B" : "Width B",
        "H" => shape == "STRUT2" ? "Depth H (one channel)" : "Depth H",
        "W" => "Width W",
        "D" => "Depth D",
        "E" => "Wide flange E",
        "F" => "Narrow flange F",
        "L" => "Lip L",
        "ro" => "Outside corner radius",
        "ri" => shape is "DUCTR" or "RHS" ? "Inside corner radius" : "Inside bend radius",
        "d" => shape == "RBAR" ? "Diameter d" : "Depth d",
        "bf" => "Flange width bf",
        "tf" => "Flange thickness tf",
        "tw" => shape == "T" ? "Stem thickness tw" : "Web thickness tw",
        "r1" => "Root radius r1",
        "r2" => "Toe radius r2",
        "slope" => "Inner flange slope (%)",
        "a" => shape == "SBAR" ? "Size a" : "Leg a (vertical)",
        "b" => shape is "L" or "LCF" ? "Leg b (horizontal)" : shape == "TIMBER" ? "Thickness b" : "Width b",
        "r" => shape == "TSLOT" ? "Corner radius r" : "Edge radius r",
        "slot" => "Slot opening",
        "lip" => shape == "TSLOT" ? "Slot lip thickness" : "Lip depth",
        "mod" => "Module (slot pitch)",
        "uw" => "Slot undercut width",
        "sd" => "Slot depth",
        "bore" => "Centre bore",
        "ins" => "Insulation thickness",
        _ => key,
    };

    /// <param name="shape">Shape code from the catalogue.</param>
    /// <param name="value">A value by key, mm (slope in %); 0 when the shape has none.</param>
    /// <param name="withInsulation">False to leave insulation out (it isn't structural).</param>
    public static ProfileOutline Build(string shape, Func<string, double> value, bool withInsulation = true)
    {
        ArgumentNullException.ThrowIfNull(value);
        var loops = new List<OutlineLoop>();
        var shearKind = ShearCentreKind.AtCentroid;
        double scx = 0, scy = 0;
        var t = value("t");
        var ri = value("ri");
        var ro = ri + t;
        var ins = withInsulation ? value("ins") : 0;

        void Shear(double x, double y)
        {
            shearKind = ShearCentreKind.Given;
            scx = x;
            scy = y;
        }

        switch (shape)
        {
            case "CHS" or "DUCTC":
                loops.Add(Circle(value("OD") / 2 + Math.Max(ins, 0)));
                loops.Add(Circle((value("OD") / 2) - t));
                if (ins > 0)
                {
                    loops.Add(Circle(value("OD") / 2) with { Construction = true });
                }

                break;
            case "RBAR":
                loops.Add(Circle(value("d") / 2));
                break;
            case "RHS":
                loops.Add(Rect(value("B"), value("H"), value("ro")));
                loops.Add(Rect(value("B") - (2 * t), value("H") - (2 * t), value("ri")));
                break;
            case "DUCTR" or "DUCTO":
                {
                    var w = value("W");
                    var h = value("H");
                    if (shape == "DUCTO")
                    {
                        ri = (h / 2) - t;
                        ro = h / 2;
                    }

                    loops.Add(Rect(w + (2 * ins), h + (2 * ins), ro + ins));
                    loops.Add(Rect(w - (2 * t), h - (2 * t), ri));
                    if (ins > 0)
                    {
                        loops.Add(Rect(w, h, ro) with { Construction = true });
                    }

                    break;
                }

            case "FLAT":
                loops.Add(Rect(value("b"), value("t"), 0));
                break;
            case "SBAR":
                loops.Add(Rect(value("a"), value("a"), 0));
                break;
            case "TIMBER":
                loops.Add(Rect(value("b"), value("d"), value("r")));
                break;
            case "I" or "IT":
                {
                    // IT: tapered flanges, inner face at "slope" %, tf measured a quarter of the flange
                    // outstand from the web face (as the standards define it)
                    double d = value("d") / 2, bf = value("bf") / 2, tf = value("tf"), tw = value("tw") / 2;
                    double r1 = value("r1"), r2 = value("r2"), s = value("slope") / 100;
                    var xm = tw + ((bf - tw) / 2);
                    var yw = -d + tf + (s * (xm - tw));
                    var yt = -d + tf - (s * (bf - xm));
                    loops.Add(Poly(
                        [-bf, bf, bf, tw, tw, bf, bf, -bf, -bf, -tw, -tw, -bf],
                        [-d, -d, yt, yw, -yw, -yt, d, d, -yt, -yw, yw, yt],
                        [0, 0, r2, r1, r1, r2, 0, 0, r2, r1, r1, r2]));
                    break;
                }

            case "T":
                {
                    // Flange on top, stem down
                    double d = value("d"), bf = value("bf") / 2, tf = value("tf"), tw = value("tw") / 2, r1 = value("r1");
                    loops.Add(Poly(
                        [-bf, bf, bf, tw, tw, -tw, -tw, -bf],
                        [d, d, d - tf, d - tf, 0, 0, d - tf, d - tf],
                        [0, 0, 0, r1, 0, 0, r1, 0]));
                    Shear(0, d - (tf / 2));
                    break;
                }

            case "C":
                {
                    // Back of the web at the left. Tapered flanges: inner face slopes at "slope" % and tf is
                    // measured at half the flange width; 0 % = parallel.
                    double d = value("d") / 2, bf = value("bf"), tf = value("tf"), tw = value("tw");
                    double r1 = value("r1"), r2 = value("r2"), s = value("slope") / 100;
                    double x0 = -bf / 2, xw = x0 + tw, xt = bf / 2, xm = 0;
                    var yw = -d + tf + (s * (xm - xw));
                    var yt = -d + tf - (s * (xt - xm));
                    loops.Add(Poly(
                        [x0, xt, xt, xw, xw, xt, xt, x0],
                        [-d, -d, yt, yw, -yw, -yt, d, d],
                        [0, 0, r2, r1, r1, r2, 0, 0]));
                    double b = bf - (tw / 2), hh = (2 * d) - tf;
                    Shear(x0 + (tw / 2) - (3 * b * b * tf / ((6 * b * tf) + (hh * tw))), 0);
                    break;
                }

            case "CCF":
                {
                    // Cold-formed channel: web at the left, flanges to the right
                    double d = value("d"), bf = value("bf");
                    loops.Add(Poly(
                        [0, bf, bf, t, t, bf, bf, 0],
                        [0, 0, t, t, d - t, d - t, d, d],
                        [ro, 0, 0, ri, ri, 0, 0, ro]));
                    double b = bf - (t / 2), hh = d - t;
                    Shear((t / 2) - (3 * b * b / ((6 * b) + hh)), d / 2);
                    break;
                }

            case "LC":
                {
                    // Lipped C (purlin): web at the left, lips turned in
                    double d = value("D"), bf = value("B"), lip = value("L");
                    loops.Add(Poly(
                        [0, bf, bf, bf - t, bf - t, t, t, bf - t, bf - t, bf, bf, 0],
                        [0, 0, lip, lip, t, t, d - t, d - t, d - lip, d - lip, d, d],
                        [ro, ro, 0, 0, ri, ri, ri, ri, 0, 0, ro, ro]));
                    double b = bf - t, hh = d - t, cc = lip - (t / 2);
                    var e = b * ((3 * hh * hh * b) + (cc * ((6 * hh * hh) - (8 * cc * cc)))) /
                        ((hh * hh * hh) + (6 * hh * hh * b) + (cc * ((8 * cc * cc) - (12 * hh * cc) + (6 * hh * hh))));
                    Shear((t / 2) - e, d / 2);
                    break;
                }

            case "LZ":
                {
                    // Z purlin: web at x 0..t, flange E to the right at the bottom, flange F to the left at
                    // the top, lips turned in
                    double d = value("D"), e = value("E"), f = value("F"), lip = value("L");
                    loops.Add(Poly(
                        [0, e, e, e - t, e - t, t, t, t - f, t - f, (2 * t) - f, (2 * t) - f, 0],
                        [0, 0, lip, lip, t, t, d, d, d - lip, d - lip, d - t, d - t],
                        [ro, ro, 0, 0, ri, ri, ro, ro, 0, 0, ri, ri]));
                    break;
                }

            case "L":
                {
                    // Leg a up the left side, leg b along the bottom, heel bottom-left
                    double a = value("a"), b = value("b"), r1 = value("r1"), r2 = value("r2");
                    loops.Add(Poly([0, b, b, t, t, 0], [0, 0, t, t, a, a], [0, 0, r2, r1, r2, 0]));
                    Shear(t / 2, t / 2);
                    break;
                }

            case "LCF":
                {
                    double a = value("a"), b = value("b");
                    loops.Add(Poly([0, b, b, t, t, 0], [0, 0, t, t, a, a], [ro, 0, 0, ri, 0, 0]));
                    Shear(t / 2, t / 2);
                    break;
                }

            case "STRUT" or "STRUT2":
                {
                    // Opening at the top, lips turned in and down. STRUT2 = two channels back to back (the
                    // second one opens downwards).
                    double w = value("W"), h = value("H"), lip = value("lip");
                    double xs1 = (w - value("slot")) / 2, xs2 = (w + value("slot")) / 2;
                    double[] ux = [w, xs2, xs2, xs2 + t, xs2 + t, w - t, w - t, t, t, xs1 - t, xs1 - t, xs1, xs1, 0];
                    double[] uy = [h, h, h - lip, h - lip, h - t, h - t, t, t, h - t, h - t, h - lip, h - lip, h, h];
                    double[] ur = [ro, ro, 0, 0, ri, ri, ri, ri, ri, ri, 0, 0, ro, ro];
                    var corners = Enumerable.Range(0, 14).Select(i => new Corner(ux[i], uy[i], ur[i])).ToList();
                    if (shape == "STRUT")
                    {
                        corners.Add(new(0, 0, ro));
                        corners.Add(new(w, 0, ro));
                        shearKind = ShearCentreKind.Unknown;
                    }
                    else
                    {
                        corners.AddRange(Enumerable.Range(0, 14).Select(i => new Corner(ux[13 - i], -uy[13 - i], ur[13 - i])));
                    }

                    loops.Add(new OutlineLoop(corners));
                    break;
                }

            case "TSLOT":
                TSlot(value, loops);
                break;
        }

        return Centre(loops, shearKind, scx, scy);
    }

    private static OutlineLoop Circle(double radius, double x = 0, double y = 0) => new(null, radius, x, y);

    private static OutlineLoop Rect(double w, double h, double r) =>
        Poly([-w / 2, w / 2, w / 2, -w / 2], [-h / 2, -h / 2, h / 2, h / 2], [r, r, r, r]);

    private static OutlineLoop Poly(double[] x, double[] y, double[] r) =>
        new([.. x.Select((v, i) => new Corner(v, y[i], r[i]))]);

    /// <summary>T-slot framing (simplified): square module cells, a T-slot in the middle of every module on
    /// each face, a bore at the centre of every cell.</summary>
    private static void TSlot(Func<string, double> value, List<OutlineLoop> loops)
    {
        double w = value("W"), h = value("H"), module = value("mod"), slot = value("slot"), lip = value("lip");
        double undercut = value("uw"), depth = value("sd"), r = value("r");
        (double X, double Y)[] corners = [(0, 0), (w, 0), (w, h), (0, h)];
        (double X, double Y)[] along = [(1, 0), (0, 1), (-1, 0), (0, -1)];
        (double X, double Y)[] into = [(0, 1), (-1, 0), (0, -1), (1, 0)];
        double[] across = [-slot / 2, -slot / 2, -undercut / 2, -undercut / 2, undercut / 2, undercut / 2, slot / 2, slot / 2];
        double[] down = [0, lip, lip, depth, depth, lip, lip, 0];
        var points = new List<Corner>();
        for (var k = 0; k < 4; k++)
        {
            points.Add(new(corners[k].X, corners[k].Y, r));
            var cells = Cells(k % 2 == 0 ? w : h, module);
            for (var j = 0; j < cells; j++)
            {
                var centre = (module / 2) + (j * module);
                for (var i = 0; i < 8; i++)
                {
                    points.Add(new(
                        corners[k].X + (along[k].X * (centre + across[i])) + (into[k].X * down[i]),
                        corners[k].Y + (along[k].Y * (centre + across[i])) + (into[k].Y * down[i]),
                        0));
                }
            }
        }

        loops.Add(new OutlineLoop(points));
        for (var j = 0; j < Cells(w, module); j++)
        {
            for (var k = 0; k < Cells(h, module); k++)
            {
                loops.Add(Circle(value("bore") / 2, (module / 2) + (j * module), (module / 2) + (k * module)));
            }
        }
    }

    private static int Cells(double length, double module) => module > 0 ? Math.Clamp((int)Math.Round(length / module), 0, 50) : 0;

    /// <summary>Moves everything so the middle of the bounding box is the origin.</summary>
    private static ProfileOutline Centre(List<OutlineLoop> loops, ShearCentreKind shearKind, double scx, double scy)
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        foreach (var loop in loops)
        {
            var points = loop.Corners is { } corners
                ? corners.Select(c => (c.X, c.Y))
                : [(loop.CentreX - loop.Radius, loop.CentreY - loop.Radius), (loop.CentreX + loop.Radius, loop.CentreY + loop.Radius)];
            foreach (var (x, y) in points)
            {
                x0 = Math.Min(x0, x);
                x1 = Math.Max(x1, x);
                y0 = Math.Min(y0, y);
                y1 = Math.Max(y1, y);
            }
        }

        double cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;
        var moved = loops.Select(l => l.Corners is { } corners
            ? l with { Corners = [.. corners.Select(c => new Corner(c.X - cx, c.Y - cy, c.R))] }
            : l with { CentreX = l.CentreX - cx, CentreY = l.CentreY - cy }).ToList();
        return new ProfileOutline(moved, shearKind, scx - cx, scy - cy);
    }
}
