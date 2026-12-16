using System.Globalization;
using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Drawing;

/// <summary>
/// The drawing of a fastener: a side view with its axis horizontal (head or socket end on the left) and the
/// view from that end on its left (third angle). Every size comes from the resolved spec, so the drawing and
/// the built part can't disagree.
/// </summary>
public static class FastenerDrawing
{
    private const double Sin60 = 0.86602540378443864676;

    public static DrawingSheet Build(FastenerEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (!evaluation.IsValid)
        {
            throw new ArgumentException("The fastener has problems: " + string.Join(" ", evaluation.Problems), nameof(evaluation));
        }

        var spec = evaluation.Spec!;
        var (side, end, notes) = spec switch
        {
            HexFastenerSpec s => HexScrew(s),
            SocketScrewSpec s => SocketScrew(s),
            SetScrewSpec s => SetScrew(s),
            NutSpec s => Nut(s),
            WasherSpec s => Washer(s),
            PinSpec s => Pin(s),
            _ => throw new ArgumentException($"No drawing for {spec.GetType().Name}.", nameof(evaluation)),
        };
        if (evaluation.IsCustom)
        {
            notes.Add("CUSTOM: dimensions changed from the standard.");
        }

        var title = new TitleBlock(evaluation.Description, evaluation.FileStem, evaluation.Standard, spec.Material, spec.Grade);
        return SheetLayout.Compose(title, [end, side], notes);
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static List<string> ThreadNotes(IFastenerSpec spec, string tolerance) =>
    [
        spec.ThreadMode switch
        {
            ThreadMode.Modelled => $"Thread {HexFasteners.ThreadCallout(spec)} - {tolerance}, modelled.",
            ThreadMode.Cosmetic => $"Thread {HexFasteners.ThreadCallout(spec)} - {tolerance}, cosmetic.",
            _ => $"Thread {HexFasteners.ThreadCallout(spec)} - {tolerance}, not modelled.",
        },
    ];

    // ---------------------------------------------------------------- shared shapes

    /// <summary>Side view of a hex prism from uLeft to uRight, corners top and bottom (so three faces show),
    /// with the cone chamfer on either end as it really projects.</summary>
    private static void HexSide(View view, double s, double uLeft, double uRight, bool chamferLeft, bool chamferRight,
        double faceFactor, double angleDeg)
    {
        var a = s / 2;
        var half = s / Math.Sqrt(3) / 2; // half a side of the hexagon
        var corner = 2 * half;
        var r0 = faceFactor * a;
        var tan = Math.Tan(angleDeg * Math.PI / 180);
        double Depth(double radius) => Math.Max(0, radius - r0) * tan;

        var left = chamferLeft ? Depth(corner) : 0;
        var right = chamferRight ? Depth(corner) : 0;
        view.Mirrored(LineStyle.Visible, (uLeft + left, corner), (uRight - right, corner));
        view.Mirrored(LineStyle.Visible, (uLeft + left, corner / 2), (uRight - right, corner / 2));

        foreach (var (u, chamfered, inward) in new[] { (uLeft, chamferLeft, 1.0), (uRight, chamferRight, -1.0) })
        {
            if (!chamfered)
            {
                view.Line(LineStyle.Visible, u, -corner, u, corner);
                continue;
            }

            var face = Math.Min(r0, corner);
            view.Line(LineStyle.Visible, u, -face, u, face);
            // The outline of the cone, from the edge of the end face out to the corners
            view.Mirrored(LineStyle.Visible, (u, face), (u + (inward * Depth(corner)), corner));
            // The curve the cone leaves on each of the three faces that can be seen
            foreach (var turn in new[] { -1.0, 0, 1 })
            {
                var points = Enumerable.Range(0, 17).Select(i =>
                {
                    var t = -half + (2 * half * i / 16);
                    var v = turn == 0 ? t : (turn * a * Sin60) + (t / 2);
                    return (U: u + (inward * Depth(Math.Sqrt((a * a) + (t * t)))), V: v);
                }).ToArray();
                view.Poly(LineStyle.Visible, false, points);
            }
        }
    }

    /// <summary>A hexagon with corners top and bottom (flats left and right).</summary>
    private static void HexEnd(View view, double s, LineStyle style = LineStyle.Visible)
    {
        var r = s / Math.Sqrt(3);
        view.Poly(style, true, [.. Enumerable.Range(0, 6).Select(i =>
        {
            var a = (90 + (60 * i)) * Math.PI / 180;
            return (r * Math.Cos(a), r * Math.Sin(a));
        })]);
    }

    /// <summary>A hex socket seen from the side: its corners and edges dashed, with the flat bottom.</summary>
    private static void SocketHidden(View view, double s, double uMouth, double depth)
    {
        var corner = s / Math.Sqrt(3);
        var bottom = uMouth + depth;
        view.Mirrored(LineStyle.Hidden, (uMouth, corner), (bottom, corner));
        view.Mirrored(LineStyle.Hidden, (uMouth, corner / 2), (bottom, corner / 2));
        view.Line(LineStyle.Hidden, bottom, -corner, bottom, corner);
    }

    /// <summary>The plain and threaded shank from the seating face (u = from) to the tip.</summary>
    private static void Shank(View view, IScrewSpec spec, double from, double to)
    {
        var r = spec.Size.D / 2;
        var c = spec.TipChamferOn ? spec.TipChamfer : 0;
        var minor = MetricData.ExternalMinorDiameter(spec.Size.D, spec.Pitch) / 2;
        view.Mirrored(LineStyle.Visible, (from, r), (to - c, r), (to, r - c), (to, 0));
        if (c > 0)
        {
            view.Line(LineStyle.Visible, to - c, -r, to - c, r);
        }

        var threadFrom = Math.Max(from, to - spec.ThreadLength);
        view.Mirrored(LineStyle.Thin, (threadFrom, minor), (to, minor));
        if (spec.IsPartiallyThreaded)
        {
            view.Line(LineStyle.Visible, threadFrom, -r, threadFrom, r);
        }
    }

    // ---------------------------------------------------------------- families

    private static (ViewPlan Side, ViewPlan End, List<string> Notes) HexScrew(HexFastenerSpec spec)
    {
        var (s, k, length, d) = (spec.AcrossFlats, spec.HeadHeight, spec.Length, spec.D);
        var corner = s / Math.Sqrt(3);
        var rf = spec.FlangeDiameter / 2;
        var top = Math.Max(corner, rf);
        var flange = spec.HasFlange ? spec.FlangeThickness : 0;

        var side = new ViewPlan(-k, length, -top, top, view =>
        {
            HexSide(view, s, -k, -flange, spec.HeadChamferOn, false, spec.ChamferFaceFactor, spec.ChamferAngleDeg);
            if (spec.HasFlange)
            {
                view.Poly(LineStyle.Visible, true, (-flange, -rf), (0, -rf), (0, rf), (-flange, rf));
            }

            Shank(view, spec, 0, length);
            view.CentreLine(-k, 0, length, 0);
            view.Horizontal(-k, top, 0, top, -7, F(k));
            view.Horizontal(0, -d / 2, length, -(d / 2) + (spec.TipChamferOn ? spec.TipChamfer : 0), 8 + ((top - (d / 2)) * view.Scale), F(length));
            if (spec.IsPartiallyThreaded)
            {
                view.Horizontal(length - spec.ThreadLength, d / 2, length, d / 2, -6, F(spec.ThreadLength));
            }

            view.Vertical(-d / 2, length, d / 2, length, 9, HexFasteners.ThreadCallout(spec));
        });

        var end = new ViewPlan(-Math.Max(s / 2, rf), Math.Max(s / 2, rf), -top, top, view =>
        {
            HexEnd(view, s);
            if (spec.HeadChamferOn)
            {
                view.Circle(LineStyle.Visible, 0, 0, spec.ChamferFaceFactor * s / 2);
            }

            if (spec.HasFlange)
            {
                view.Circle(LineStyle.Visible, 0, 0, rf);
                view.Horizontal(-rf, 0, rf, 0, -8 - ((top - 0) * view.Scale), "dc " + F(spec.FlangeDiameter));
            }

            view.CentreMarks(top);
            view.Horizontal(-s / 2, -corner / 2, s / 2, -corner / 2, 8 + ((top - (corner / 2)) * view.Scale), "s " + F(s));
            view.Vertical(-corner, 0, corner, 0, -8 - (top * view.Scale), "e " + F(2 * corner)); // clear of the centre line
        });

        return (side, end, ThreadNotes(spec, "6g"));
    }

    private static (ViewPlan Side, ViewPlan End, List<string> Notes) SocketScrew(SocketScrewSpec spec)
    {
        var (k, d, dk, s) = (spec.HeadHeight, spec.D, spec.HeadDiameter, spec.SocketAcrossFlats);
        var (rk, rc) = (dk / 2, spec.CollarDiameter / 2);
        var top = Math.Max(rk, rc);
        var recipe = SocketScrewRecipe.Expected(spec); // the true top of a button head after its socket
        var zTop = recipe.BoundsMm.MaxZ;
        var tip = spec.ShankLength;
        var head = new List<string>();

        var side = new ViewPlan(-k, tip, -top, top, view =>
        {
            if (spec.IsCountersunk)
            {
                view.Poly(LineStyle.Visible, true, (-k, -rk), (0, -d / 2), (0, d / 2), (-k, rk));
            }
            else if (spec.Type.Family == FastenerFamily.ButtonHead)
            {
                // The recipe's own dome, cut off flat where the socket takes the crown away
                var dome = (RevolveProfile)SocketScrewRecipe.Build(
                    new FastenerEvaluation([], null, "", "", "", false, [], new Dictionary<string, string>(), spec))
                    .Operations.First(o => o.Name == "Button Head");
                var zBase = spec.CollarThickness;
                var outline = dome.Outline(24).Where(p => p.Z > zBase && p.R > 0).Select(p => (U: -Math.Min(p.Z, zTop), V: p.R))
                    .Prepend((-zBase, rk)).Prepend((-zBase, 0.0)).Append((-zTop, 0.0)).ToArray();
                view.Mirrored(LineStyle.Visible, outline);
                if (spec.HasCollar)
                {
                    view.Poly(LineStyle.Visible, true, (-zBase, -rc), (0, -rc), (0, rc), (-zBase, rc));
                }
            }
            else
            {
                var round = spec.HasHeadFinish ? 0.08 * dk : 0;
                var corner = new (double U, double V)[9];
                for (var i = 0; i < corner.Length; i++)
                {
                    var a = Math.PI / 2 * i / (corner.Length - 1);
                    corner[i] = (-k + round - (round * Math.Sin(a)), rk - round + (round * Math.Cos(a)));
                }

                view.Mirrored(LineStyle.Visible, [(0, 0), (0, rk), .. corner, (-k, 0)]);
            }

            SocketHidden(view, s, -zTop, spec.SocketDepth + (zTop - k));
            Shank(view, spec, 0, tip);
            view.CentreLine(-k, 0, tip, 0);
            var lengthFrom = spec.IsCountersunk ? -k : 0;
            view.Horizontal(lengthFrom, spec.IsCountersunk ? -rk : -d / 2, tip, -(d / 2) + (spec.TipChamferOn ? spec.TipChamfer : 0),
                8 + (spec.IsCountersunk ? 0 : (top - (d / 2)) * view.Scale), F(spec.Length));
            view.Horizontal(-k, top, 0, top, -7, F(k));
            view.Horizontal(-zTop, -s / Math.Sqrt(3), -(k - spec.SocketDepth), -s / Math.Sqrt(3),
                18 + ((top - (s / Math.Sqrt(3))) * view.Scale), "t " + F(spec.SocketDepth));
            if (((IScrewSpec)spec).IsPartiallyThreaded)
            {
                view.Horizontal(tip - spec.ThreadLength, d / 2, tip, d / 2, -6, F(spec.ThreadLength));
            }

            view.Vertical(-d / 2, tip, d / 2, tip, 9, HexFasteners.ThreadCallout(spec));
            view.Vertical(-rk, -k, rk, -k, -8, "dk " + F(dk));
        });

        var end = new ViewPlan(-top, top, -top, top, view =>
        {
            view.Circle(LineStyle.Visible, 0, 0, rk);
            if (spec.HasCollar)
            {
                view.Circle(LineStyle.Visible, 0, 0, rc);
            }

            HexEnd(view, s);
            if (spec.HasHeadFinish)
            {
                view.Circle(LineStyle.Visible, 0, 0, 0.7 * s);
                view.Circle(LineStyle.Visible, 0, 0, rk - (0.08 * dk));
            }

            view.CentreMarks(top);
            var corner = s / Math.Sqrt(3);
            view.Horizontal(-s / 2, -corner / 2, s / 2, -corner / 2, 8 + ((top - (corner / 2)) * view.Scale), "s " + F(s));
            if (spec.HasCollar)
            {
                view.Vertical(-rc, 0, rc, 0, -8 - (top * view.Scale), "dc " + F(spec.CollarDiameter));
            }
        });

        head.AddRange(ThreadNotes(spec, "6g"));
        if (spec.IsCountersunk)
        {
            head.Add("90° countersunk head. Length is overall.");
        }

        return (side, end, head);
    }

    private static (ViewPlan Side, ViewPlan End, List<string> Notes) SetScrew(SetScrewSpec spec)
    {
        var (d, r, length, s) = (spec.D, spec.D / 2, spec.Length, spec.SocketAcrossFlats);
        var minor = MetricData.ExternalMinorDiameter(d, spec.Pitch) / 2;
        var c = spec.EndChamfer;
        var tipRadius = spec.Type.Point switch
        {
            SetPoint.Flat or SetPoint.Dog => spec.PointDiameter / 2,
            SetPoint.Cup => spec.CupDiameter / 2,
            _ => Math.Max(0, r - spec.PointLength),
        };

        var side = new ViewPlan(0, length, -r, r, view =>
        {
            // Socket end at u = 0, point at u = length
            view.Line(LineStyle.Visible, 0, -(r - c), 0, r - c);
            view.Mirrored(LineStyle.Visible, (0, r - c), (c, r));
            view.Line(LineStyle.Visible, c, -r, c, r);
            var shoulder = length - spec.PointLength;
            switch (spec.Type.Point)
            {
                case SetPoint.Dog:
                    var rp = spec.PointDiameter / 2;
                    var step = length - spec.DogLength;
                    view.Mirrored(LineStyle.Visible, (c, r), (step - (r - rp), r), (step, rp), (length, rp), (length, 0));
                    view.Line(LineStyle.Visible, step - (r - rp), -r, step - (r - rp), r);
                    view.Line(LineStyle.Visible, step, -rp, step, rp);
                    view.Horizontal(step, -rp, length, -rp, 8 + ((r - rp) * view.Scale), F(spec.DogLength));
                    break;
                default:
                    view.Mirrored(LineStyle.Visible, (c, r), (length - (r - tipRadius), r), (length, tipRadius), (length, 0));
                    view.Line(LineStyle.Visible, length - (r - tipRadius), -r, length - (r - tipRadius), r);
                    if (spec.Type.Point == SetPoint.Cup)
                    {
                        var cup = 0.75 * spec.CupDiameter / 2;
                        view.Mirrored(LineStyle.Hidden, (length, cup), (length - (0.6 * cup), 0));
                    }

                    break;
            }

            view.Mirrored(LineStyle.Thin, (c, minor), (Math.Max(c, shoulder), minor));
            SocketHidden(view, s, 0, spec.SocketDepth);
            view.CentreLine(0, 0, length, 0);
            view.Horizontal(0, -(r - c), length, -tipRadius, 16, F(length));
            view.Horizontal(0, r, spec.SocketDepth, r, -7, "t " + F(spec.SocketDepth));
            view.Vertical(-r, length, r, length, 9, HexFasteners.ThreadCallout(spec));
        });

        var end = new ViewPlan(-r, r, -r, r, view =>
        {
            view.Circle(LineStyle.Visible, 0, 0, r);
            view.Circle(LineStyle.Visible, 0, 0, r - c);
            HexEnd(view, s);
            view.CentreMarks(r);
            var corner = s / Math.Sqrt(3);
            view.Horizontal(-s / 2, -corner / 2, s / 2, -corner / 2, 8 + ((r - (corner / 2)) * view.Scale), "s " + F(s));
        });

        var notes = ThreadNotes(spec, "6g");
        notes.Add(spec.Type.Point switch
        {
            SetPoint.Flat => $"Flat point, diameter {F(spec.PointDiameter)}.",
            SetPoint.Cone => "90° cone point.",
            SetPoint.Dog => $"Dog point, diameter {F(spec.PointDiameter)}.",
            _ => $"Cup point, diameter {F(spec.CupDiameter)}.",
        });
        return (side, end, notes);
    }

    private static (ViewPlan Side, ViewPlan End, List<string> Notes) Nut(NutSpec spec)
    {
        var (s, m, d) = (spec.AcrossFlats, spec.Height, spec.D);
        var corner = s / Math.Sqrt(3);
        var bore = spec.BoreDiameter / 2;
        var rf = spec.FlangeDiameter / 2;
        var top = Math.Max(corner, rf);
        var height = spec.HasInsert ? spec.OverallHeight : m;
        var flange = spec.HasFlange ? spec.FlangeThickness : 0;
        var washer = spec.WasherFaceOn ? HexNuts.WasherFaceHeight(d) : 0;
        var both = spec.ChamferOn && HexNuts.ChamferedSides(spec) == 2;

        var side = new ViewPlan(-height, 0, -top, top, view =>
        {
            // Bearing face on the right at u = 0
            HexSide(view, s, -m, -flange - washer, spec.ChamferOn, both, spec.ChamferFaceFactor, spec.ChamferAngleDeg);
            if (spec.HasFlange)
            {
                view.Poly(LineStyle.Visible, true, (-flange, -rf), (0, -rf), (0, rf), (-flange, rf));
            }

            if (spec.WasherFaceOn)
            {
                var rw = spec.WasherFaceDiameter / 2;
                view.Poly(LineStyle.Visible, true, (-washer, -rw), (0, -rw), (0, rw), (-washer, rw));
            }

            if (spec.HasInsert)
            {
                var collar = spec.CollarRadius;
                var round = Math.Min(0.3 * (height - m), 0.4 * (collar - spec.CounterboreRadius));
                view.Mirrored(LineStyle.Visible, (-m, collar), (-height + round, collar), (-height, collar - round), (-height, 0));
                view.Mirrored(LineStyle.Hidden, (-height, spec.CounterboreRadius), (-m, spec.CounterboreRadius));
            }

            var from = spec.HasInsert ? -m : -height;
            view.Mirrored(LineStyle.Hidden, (from, bore), (0, bore));
            view.Mirrored(LineStyle.Hidden, (from, d / 2), (0, d / 2));
            view.CentreLine(-height, 0, 0, 0);
            view.Horizontal(-height, -top, 0, -top, 9, (spec.HasInsert ? "h " : "m ") + F(height));
            if (spec.HasInsert)
            {
                view.Horizontal(-m, top, 0, top, -7, "m " + F(m));
            }

            if (spec.HasFlange)
            {
                view.Vertical(-rf, 0, rf, 0, 9, "dc " + F(spec.FlangeDiameter));
                view.Horizontal(-flange, rf, 0, rf, -7, "c " + F(flange));
            }
        });

        var reach = Math.Max(s / 2, rf);
        var end = new ViewPlan(-reach, reach, -top, top, view =>
        {
            HexEnd(view, s);
            if (spec.ChamferOn)
            {
                view.Circle(LineStyle.Visible, 0, 0, spec.ChamferFaceFactor * s / 2);
            }

            if (spec.HasFlange)
            {
                view.Circle(LineStyle.Visible, 0, 0, rf);
            }

            if (spec.HasInsert)
            {
                view.Circle(LineStyle.Visible, 0, 0, spec.CollarRadius);
                view.Circle(LineStyle.Visible, 0, 0, spec.CounterboreRadius);
                view.Circle(LineStyle.Visible, 0, 0, 0.95 * bore);
            }
            else
            {
                view.Circle(LineStyle.Visible, 0, 0, bore);
                view.Arc(LineStyle.Thin, 0, 0, d / 2, 100, 270); // ISO 6410: internal thread, major diameter
                if (spec.CountersinkOn)
                {
                    view.Circle(LineStyle.Visible, 0, 0, 1.05 * d / 2);
                }
            }

            view.CentreMarks(top);
            view.Horizontal(-s / 2, -corner / 2, s / 2, -corner / 2, 8 + ((top - (corner / 2)) * view.Scale), "s " + F(s));
            view.Vertical(-corner, 0, corner, 0, -8 - (top * view.Scale), "e " + F(2 * corner)); // clear of the centre line
            var at = d / 2 * Math.Sqrt(0.5);
            view.Leader(at, at, (top * view.Scale) - (at * view.Scale) + 4, -((top - at) * view.Scale) - 5, HexFasteners.ThreadCallout(spec));
        });

        var notes = ThreadNotes(spec, "6H");
        if (spec.HasInsert)
        {
            notes.Add("Nylon insert is a separate body.");
        }

        return (side, end, notes);
    }

    private static (ViewPlan Side, ViewPlan End, List<string> Notes) Washer(WasherSpec spec)
    {
        var (ri, ro, h) = (spec.InsideDiameter / 2, spec.OutsideDiameter / 2, spec.Thickness);
        var chamfer = spec.Chamfered ? Washers.ChamferWidth(spec) : 0;

        var side = new ViewPlan(0, h, -ro, ro, view =>
        {
            // Sectioned through the axis, plain face on the right at u = h
            (double U, double V)[] upper = spec.Chamfered
                ? [(0, ri), (0, ro - chamfer), (h / 2, ro), (h, ro), (h, ri)]
                : [(0, ri), (0, ro), (h, ro), (h, ri)];
            (double U, double V)[] lower = [.. upper.Select(p => (p.U, -p.V))];
            view.Section(upper);
            view.Section(lower);
            view.Poly(LineStyle.Visible, true, upper);
            view.Poly(LineStyle.Visible, true, lower);
            view.Line(LineStyle.Visible, 0, -ri, 0, ri);
            view.Line(LineStyle.Visible, h, -ri, h, ri);
            view.CentreLine(0, 0, h, 0);
            view.Horizontal(0, -ro + chamfer, h, -ro + chamfer, 9 + (chamfer * view.Scale), "h " + F(h));
            view.Vertical(-ri, h, ri, h, 8, "d1 " + F(spec.InsideDiameter));
            view.Vertical(-ro, h, ro, h, 18, "d2 " + F(spec.OutsideDiameter));
        });

        var end = new ViewPlan(-ro, ro, -ro, ro, view =>
        {
            view.Circle(LineStyle.Visible, 0, 0, ro);
            view.Circle(LineStyle.Visible, 0, 0, ri);
            if (spec.Chamfered)
            {
                view.Circle(LineStyle.Visible, 0, 0, ro - chamfer);
            }

            view.CentreMarks(ro);
        });

        List<string> notes = ["Side view in section."];
        if (spec.Chamfered)
        {
            notes.Add($"{F(Washers.ChamferAngleDeg)}° chamfer on the outer edge of one face.");
        }

        return (side, end, notes);
    }

    private static (ViewPlan Side, ViewPlan End, List<string> Notes) Pin(PinSpec spec)
    {
        var (r, length, c) = (spec.D / 2, spec.Length, spec.Chamfer);

        var side = new ViewPlan(0, length, -r, r, view =>
        {
            view.Mirrored(LineStyle.Visible, (0, 0), (0, r - c), (c, r), (length - c, r), (length, r - c), (length, 0));
            view.Line(LineStyle.Visible, c, -r, c, r);
            view.Line(LineStyle.Visible, length - c, -r, length - c, r);
            view.CentreLine(0, 0, length, 0);
            view.Horizontal(0, -(r - c), length, -(r - c), 9 + (c * view.Scale), "l " + F(length));
            view.Vertical(-r, length - c, r, length - c, 10 + (c * view.Scale), "d " + F(spec.D));
            view.Horizontal(0, r - c, c, r, -8, F(c) + " x 45°");
        });

        var end = new ViewPlan(-r, r, -r, r, view =>
        {
            view.Circle(LineStyle.Visible, 0, 0, r);
            view.Circle(LineStyle.Visible, 0, 0, r - c);
            view.CentreMarks(r);
        });

        return (side, end, ["Both ends chamfered."]);
    }
}
