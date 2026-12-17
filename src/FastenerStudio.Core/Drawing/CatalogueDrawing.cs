using System.Globalization;
using System.Text.RegularExpressions;
using FastenerStudio.Core.Bearings.Catalogue;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Drawing;

/// <summary>A catalogue bearing as it will be built: the view along its axis, a section through it, and what the
/// catalogue says about it.</summary>
public static partial class CatalogueDrawingSheet
{
    private static readonly (string Symbol, string Words)[] Ratings = [("C", "DYNAMIC"), ("C0", "STATIC")];
    private static readonly string[] SpeedKinds = ["Reference", "Limiting"];

    public static DrawingSheet Build(CatalogueDetail detail, CatalogueModel model)
    {
        ArgumentNullException.ThrowIfNull(detail);
        ArgumentNullException.ThrowIfNull(model);
        var bearing = detail.Bearing;
        var title = new TitleBlock(
            model.Recipe.Properties["Description"] + (model.Envelope ? " (SIMPLIFIED)" : ""),
            model.Recipe.FileStem!, model.Recipe.Material!, TitleData.NotApplicable, TitleData.NotApplicable,
            TitleData.Weight(bearing.Mass, model.Recipe.Expected!.VolumeMm3 ?? 0, model.Recipe.Material!));
        return Views(detail, model, title, Tables(detail, "SKF", Representative(model)));
    }

    /// <summary>The two views of a modelled bearing under the title given, beside any tables.</summary>
    internal static DrawingSheet Views(CatalogueDetail detail, CatalogueModel model, TitleBlock title, List<SheetTable>? tables)
    {
        var bearing = detail.Bearing;
        var bodies = model.Recipe.Operations.OfType<RevolveProfile>().ToList();
        var patterns = model.Recipe.Operations.OfType<PatternedRevolve>().ToList();
        var elements = patterns.Where(p => p.CutsFrom is null).ToList();
        var pockets = patterns.Where(p => p.CutsFrom is not null).ToList();
        var (ri, ro, h) = (bearing.Bore!.Value / 2, bearing.Outside!.Value / 2, bearing.Width!.Value / 2);
        static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        // The furthest anything reaches: the snap ring stands outside the bearing
        var reach = bodies.Max(b => b.Points.Max(p => p.R));
        // Along the axis the part isn't always centred, or as long as the width: an insert bearing, a cam follower
        var (low, high) = (bodies.Min(b => b.Points.Min(p => p.Z)), bodies.Max(b => b.Points.Max(p => p.Z)));
        foreach (var set in elements)
        {
            var box = set.Bounds(PartAxis.Y);
            (low, high, reach) = (Math.Min(low, box.MinY), Math.Max(high, box.MaxY), Math.Max(reach, box.MaxX));
        }

        // What the section cuts through: every ring whole, a cage with its pockets out of it
        var solids = bodies.SelectMany(body =>
        {
            var holes = pockets.Where(p => body.Points.SequenceEqual(p.CutsFrom!.Profile(body.Name, body.Body!).Points)).ToList();
            return holes.Count > 0 ? CutBand(body, holes) : [[.. body.Outline(10).Select(p => (p.Z, p.R))]];
        }).ToList();

        var section = new ViewPlan(view =>
        {
            foreach (var upper in solids)
            {
                (double U, double V)[] lower = [.. upper.Select(p => (p.U, -p.V))];
                // A solid on the axis is one outline: there is no edge along the axis
                (double U, double V)[][] halves = upper.Count(p => p.V == 0) == 2
                    ? [[.. upper, .. lower.Where(p => p.V != 0).Reverse()]]
                    : [upper, lower];
                foreach (var outline in halves)
                {
                    view.Section(outline);
                    view.Poly(LineStyle.Visible, true, outline);
                }
            }

            // Balls and rollers aren't hatched: they are shown whole, in both halves
            foreach (var set in elements)
            {
                (double U, double V)[] shape = [.. CrossSection(set).Select(p => (p.Z, p.R))];
                view.Poly(LineStyle.Visible, true, shape);
                view.Poly(LineStyle.Visible, true, [.. shape.Select(p => (p.U, -p.V))]);
                var half = 1.15 * set.Element.Points.Max(p => Math.Abs(p.Z));
                var (from, to) = (set.Meridian(new(-half, 0)), set.Meridian(new(half, 0)));
                view.CentreLine(from.Z, from.R, to.Z, to.R);
                view.CentreLine(from.Z, -from.R, to.Z, -to.R);
            }

            view.CentreLine(low, 0, high, 0);
            // The catalogue's letter for it, unless what is drawn is longer than that figure
            var overall = Math.Abs(high - low - (2 * h)) > 0.01 ? ""
                : CatalogueReader.Chapter(bearing.Section) switch { 5 or 11 or 13 => "H ", 8 => "T ", _ => "B " };
            view.Horizontal(low, -ro, high, -ro, 10, overall + F(high - low));
            // The bore is dimensioned from the part that has it: a double direction thrust bearing's is inside
            var seat = model.Recipe.Operations.OfType<MateReference>().First(m => m.Name == "Shaft").SeatingFaceZ!.Value;
            view.Vertical(-ri, seat, ri, seat, -9, "d " + F(2 * ri));
            view.Vertical(-ro, high, ro, high, 9 + ((reach - ro) * view.Scale), "D " + F(2 * ro));
        });

        var end = new ViewPlan(view =>
        {
            var radii = bodies.Where(b => !b.Name.Contains("Cage", StringComparison.Ordinal))
                .SelectMany(b => new[] { b.Points.Min(p => p.R), b.Points.Max(p => p.R) })
                .Append(ri).Append(ro).Distinct();
            foreach (var r in radii)
            {
                view.Circle(LineStyle.Visible, 0, 0, r);
            }

            // With nothing over them, balls and rollers lying along the axis are seen end on
            if (!bodies.Any(b => b.Name.StartsWith("Seal", StringComparison.Ordinal) || b.Name.StartsWith("Shield", StringComparison.Ordinal)))
            {
                foreach (var set in elements.Where(e => e.TiltDegrees == 0).GroupBy(e => (e.CentreR, e.Count)).Select(g => g.First()))
                {
                    var size = set.Element.Outline(10).Max(p => p.R);
                    for (var k = 0; k < set.Count; k++)
                    {
                        var (sin, cos) = Math.SinCos(2 * Math.PI * k / set.Count);
                        view.Circle(LineStyle.Visible, set.CentreR * cos, set.CentreR * sin, size);
                    }
                }
            }

            view.CentreMarks(reach);
        });

        return tables is null
            ? SheetLayout.Compose(title, [end, section])
            : SheetLayout.WithTables(SheetLayout.Compose(title, [end, section], SheetLayout.AreaBesideTables), tables);
    }

    /// <summary>A ball or roller cut along its own axis, in the plane of the section.</summary>
    private static IEnumerable<ProfilePoint> CrossSection(PatternedRevolve set)
    {
        // The element's profile starts with its two points on its axis
        var outline = set.Element.Outline(10);
        var half = outline.Skip(1).Append(outline[0]).ToList();
        return half.Concat(half.Skip(1).Take(half.Count - 2).Reverse().Select(p => new ProfilePoint(p.Z, -p.R))).Select(set.Meridian);
    }

    /// <summary>What is left of a cage's section between its pockets.</summary>
    private static List<(double U, double V)[]> CutBand(RevolveProfile band, List<PatternedRevolve> pockets)
    {
        const int Lines = 8;
        var p = band.Points;
        static double Length(ProfilePoint a, ProfilePoint b) => Math.Sqrt(Math.Pow(b.Z - a.Z, 2) + Math.Pow(b.R - a.R, 2));
        // Lines run the long way of the band, from one end to the other, and are stepped across the short way
        var alongAxis = Length(p[0], p[1]) >= Length(p[0], p[3]);
        var (from0, to0, from1, to1) = alongAxis ? (p[0], p[1], p[3], p[2]) : (p[0], p[3], p[1], p[2]);
        static ProfilePoint Lerp(ProfilePoint a, ProfilePoint b, double t) => new(a.Z + ((b.Z - a.Z) * t), a.R + ((b.R - a.R) * t));

        var holes = pockets.Select(x => CrossSection(x).ToList()).ToList();
        var kept = new List<List<(double From, double To, ProfilePoint A, ProfilePoint B)>>();
        for (var k = 0; k <= Lines; k++)
        {
            var (a, b) = (Lerp(from0, from1, (double)k / Lines), Lerp(to0, to1, (double)k / Lines));
            var gaps = new List<(double, double)>();
            foreach (var hole in holes)
            {
                var hits = new List<double>();
                for (var i = 0; i < hole.Count; i++)
                {
                    var (c, d) = (hole[i], hole[(i + 1) % hole.Count]);
                    var cross = ((b.Z - a.Z) * (d.R - c.R)) - ((b.R - a.R) * (d.Z - c.Z));
                    if (Math.Abs(cross) < 1e-12)
                    {
                        continue;
                    }

                    var t = (((c.Z - a.Z) * (d.R - c.R)) - ((c.R - a.R) * (d.Z - c.Z))) / cross;
                    var u = (((c.Z - a.Z) * (b.R - a.R)) - ((c.R - a.R) * (b.Z - a.Z))) / cross;
                    if (u is >= 0 and <= 1)
                    {
                        hits.Add(t);
                    }
                }

                if (hits.Count >= 2)
                {
                    gaps.Add((hits.Min(), hits.Max()));
                }
            }

            var pieces = new List<(double, double, ProfilePoint, ProfilePoint)>();
            var at = 0.0;
            foreach (var (start, stop) in gaps.OrderBy(g => g.Item1))
            {
                pieces.Add((at, Math.Clamp(start, at, 1), a, b));
                at = Math.Clamp(stop, at, 1);
            }

            pieces.Add((at, 1, a, b));
            kept.Add(pieces);
        }

        // A pocket that doesn't go right through would change the count from line to line: show the band whole
        if (kept.Any(line => line.Count != kept[0].Count))
        {
            return [[.. p.Select(q => (q.Z, q.R))]];
        }

        return [.. Enumerable.Range(0, kept[0].Count)
            .Where(j => kept.Any(line => line[j].To - line[j].From > 1e-3))
            .Select(j => kept.Select(line => Lerp(line[j].A, line[j].B, line[j].From))
                .Concat(kept.AsEnumerable().Reverse().Select(line => Lerp(line[j].A, line[j].B, line[j].To)))
                .Select(q => (q.Z, q.R)).ToArray())];
    }

    /// <summary>What of a modelled bearing is not from its figures.</summary>
    internal static List<(string Label, string Value)> Representative(CatalogueModel model)
    {
        var made = new List<(string, string)>();
        if (model.Envelope)
        {
            made.Add(("Shape", "Boundary ring only"));
        }
        else if (model.Recipe.Operations.OfType<PatternedRevolve>().Any())
        {
            made.Add(("Balls / rollers, cage", "Representative"));
            made.Add(("Raceways", "Representative"));
        }

        if (model.Notes.Any(n => n.Contains("seals or shields", StringComparison.Ordinal)
            || n.Contains("plain discs", StringComparison.Ordinal)))
        {
            made.Add(("Seal and shield shapes", "Representative"));
        }

        return made;
    }

    /// <summary>The tables beside a bearing's views: what the figures say about it, and what of the model is not
    /// from them. A page number of 0 means the figures are not a catalogue's.</summary>
    internal static List<SheetTable> Tables(CatalogueDetail detail, string supplier, List<(string Label, string Value)> made,
        string unrated = "Load ratings, speeds, mass: not held")
    {
        var bearing = detail.Bearing;
        var given = detail.Figures
            .Where(f => f.Value.Trim() is not ("" or "–" or "-"))
            .Select(f => f with { Value = Decimal().Replace(f.Value.Trim(), ".") })
            .DistinctBy(f => (f.Symbol, f.Unit, f.Label))
            .ToList();
        CatalogueFigure? Of(string symbol, params string[] units) => given.FirstOrDefault(f => f.Symbol == symbol && units.Contains(f.Unit));
        CatalogueFigure? Speed(string kind) => given.FirstOrDefault(f => f.Unit == "r/min" && f.Label.Contains(kind, StringComparison.OrdinalIgnoreCase));
        static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        var tables = new List<SheetTable>();
        void Add(string heading, string unit, IEnumerable<(string, string)> rows)
        {
            var list = rows.ToList();
            if (list.Count > 0)
            {
                tables.Add(new SheetTable(heading, unit, list));
            }
        }

        List<(string, string)> about = [(detail.Title, "")];
        if (detail.Page > 0)
        {
            about.Add(("Catalogue PDF page", detail.Page.ToString(CultureInfo.InvariantCulture)));
        }

        about.Add(("Seals / shields", bearing.Closure switch
            {
                "seals" => "Seals both sides",
                "shields" => "Shields both sides",
                "one-side" => "One side",
                _ => "None",
            }));
        if (bearing.Groove)
        {
            about.Add(("Snap ring groove", bearing.Designation.EndsWith("NR", StringComparison.Ordinal) ? "With snap ring" : "Yes"));
        }

        Add(supplier + " " + bearing.Designation, "", about);

        var width = CatalogueReader.Chapter(bearing.Section) switch { 5 or 11 or 13 => "Height H", 8 => "Overall width T", _ => "Width B" };
        List<(string, string)> sizes = [("Bore d", F(bearing.Bore!.Value)), ("Outside diameter D", F(bearing.Outside!.Value)), (width, F(bearing.Width!.Value))];
        sizes.AddRange(given.Where(f => f.Symbol.StartsWith('r') && f.Symbol.EndsWith("min", StringComparison.Ordinal))
            .Select(f => ($"Corner {f.Symbol}", f.Value)));
        Add("DIMENSIONS", "mm", sizes);
        Add("MOUNTING", "mm", given.Where(f => f.Unit is "mm" or "mm/in." && Abutment().IsMatch(f.Symbol))
            // A column the program has no words for is headed with its symbol's letters
            .Select(f => (Unspaced(f.Label) == Unspaced(f.Symbol) ? $"Abutment {f.Symbol}" : $"{f.Label} {f.Symbol}", f.Value)));

        var ratings = new List<(string, string)>();
        void Rating(string label, CatalogueFigure? figure)
        {
            if (figure is not null)
            {
                ratings.Add((label.Replace("{unit}", figure.Unit, StringComparison.Ordinal), figure.Value));
            }
        }

        Rating("Dynamic load C, kN", Of("C", "kN"));
        Rating("Static load C0, kN", Of("C0", "kN"));
        Rating("Fatigue load limit Pu, kN", Of("Pu", "kN"));
        foreach (var kind in SpeedKinds)
        {
            Rating($"{kind} speed, r/min", Speed(kind));
        }

        Rating("Catalogue mass, {unit}", given.FirstOrDefault(f => f.Unit is "kg" or "g"));
        if (detail.Page == 0)
        {
            ratings.Add((unrated, ""));
        }

        Add("RATINGS", "", ratings);

        Add("FACTORS", "", given.Where(f => f.Symbol is "kr" or "f0" or "e" or "Y" or "Y0" or "Y1" or "Y2" or "k1" or "k2" or "A")
            .Select(f => (f.Symbol is "kr" or "f0" ? $"{f.Label} {f.Symbol}" : $"Factor {f.Symbol}", f.Value)));

        // What the model shows that the figures don't give
        Add($"NOT {supplier} DIMENSIONS", "", made);
        return tables;
    }

    private static string Unspaced(string text) => text.Replace(" ", "", StringComparison.Ordinal);

    // The catalogue writes decimals with a comma
    [GeneratedRegex(@"(?<=\d),(?=\d)")]
    private static partial Regex Decimal();

    // Shoulder, fillet and clearance sizes around the bearing: da min, Da max, db1 max, ra max, Ca min, Ea...
    [GeneratedRegex(@"^([dDCB][abH]\d?( (min|max))?|r[abc] max|E[ab]( (min|max))?|Ha min)$")]
    private static partial Regex Abutment();
}
