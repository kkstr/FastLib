using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Bearings.Catalogue;

// Cutting raceways and seal grooves into the straight faces of a ring's section
public static partial class CatalogueShape
{
    private const double Same = 1e-6;

    /// <summary>A side of a profile that lies on the line r = At (a face along the axis) or z = At (a face across
    /// it) and covers From to To along it. Null when there is none.</summary>
    private static int? Side(RevolveProfile profile, bool alongAxis, double at, double from, double to)
    {
        for (var i = 0; i < profile.Points.Count; i++)
        {
            var (p, q) = (profile.Points[i], profile.Points[(i + 1) % profile.Points.Count]);
            var (pu, pv) = alongAxis ? (p.Z, p.R) : (p.R, p.Z);
            var (qu, qv) = alongAxis ? (q.Z, q.R) : (q.R, q.Z);
            if (Math.Abs(pv - at) < Same && Math.Abs(qv - at) < Same
                && Math.Min(pu, qu) <= from + Same && Math.Max(pu, qu) >= to - Same
                && profile.Arcs?.Any(a => a.Index == i) != true)
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>The profile with points put in after point i, and the arc (if any) from the first of them.</summary>
    private static RevolveProfile Splice(RevolveProfile profile, int i, List<ProfilePoint> added, ProfilePoint? mid)
    {
        List<ProfilePoint> points = [.. profile.Points.Take(i + 1), .. added, .. profile.Points.Skip(i + 1)];
        List<ProfileArc> arcs = [.. (profile.Arcs ?? []).Select(a => a.Index > i ? a with { Index = a.Index + added.Count } : a)];
        if (mid is { } through)
        {
            arcs.Add(new ProfileArc(i + 1, through));
        }

        return new RevolveProfile(profile.Name, points, profile.IsCut, arcs.Count > 0 ? arcs : null, profile.Body);
    }

    /// <summary>A rounded groove in a face, from one end of the chord to the other through its deepest point.
    /// Null when the face isn't there.</summary>
    private static RevolveProfile? RoundGroove(RevolveProfile ring, bool alongAxis, double at, double from, double to, double bottom)
    {
        if (Side(ring, alongAxis, at, from, to) is not { } i)
        {
            return null;
        }

        ProfilePoint At(double u, double v) => alongAxis ? new(u, v) : new(v, u);
        var p = ring.Points[i];
        var q = ring.Points[(i + 1) % ring.Points.Count];
        var rising = (alongAxis ? q.Z - p.Z : q.R - p.R) > 0;
        var (first, second) = rising ? (from, to) : (to, from);
        return Splice(ring, i, [At(first, at), At(second, at)], At((from + to) / 2, bottom));
    }

    /// <summary>A square groove in a face along the axis (at radius <paramref name="at"/>), down or up to
    /// <paramref name="bottom"/>. It may run out through either end of the face. Null when the face isn't there.</summary>
    private static RevolveProfile? SquareGroove(RevolveProfile ring, double at, double from, double to, double bottom)
    {
        if (Side(ring, true, at, from, to) is not { } i)
        {
            return null;
        }

        var count = ring.Points.Count;
        var p = ring.Points[i];
        var q = ring.Points[(i + 1) % count];
        var rising = q.Z > p.Z;
        var (first, second) = rising ? (from, to) : (to, from);
        var points = ring.Points.ToList();
        var added = new List<ProfilePoint>();

        // At an end of the face the corner itself moves down, and there is no second wall
        if (Math.Abs(first - p.Z) < Same)
        {
            points[i] = new ProfilePoint(p.Z, bottom);
        }
        else
        {
            added.Add(new(first, at));
            added.Add(new(first, bottom));
        }

        if (Math.Abs(second - q.Z) < Same)
        {
            points[(i + 1) % count] = new ProfilePoint(q.Z, bottom);
        }
        else
        {
            added.Add(new(second, bottom));
            added.Add(new(second, at));
        }

        return Splice(new RevolveProfile(ring.Name, points, ring.IsCut, ring.Arcs, ring.Body), i, added, null);
    }

    /// <summary>The face at radius <paramref name="at"/>, from -h to h, drawn afresh along <paramref name="path"/>
    /// (ascending along the axis, its ends where the face's corners go). Each arc starts at the path point given
    /// and passes through the other. Null when the face isn't there.</summary>
    private static RevolveProfile? Reface(
        RevolveProfile ring, double at, double h, List<ProfilePoint> path, List<(int From, ProfilePoint Mid)> arcs)
    {
        if (Side(ring, true, at, -h, h) is not { } i)
        {
            return null;
        }

        var next = (i + 1) % ring.Points.Count;
        var rising = ring.Points[next].Z > ring.Points[i].Z;
        var ordered = rising ? path : [.. path.AsEnumerable().Reverse()];
        var points = ring.Points.ToList();
        points[i] = ordered[0];
        points[next] = ordered[^1];
        var drawn = Splice(new RevolveProfile(ring.Name, points, ring.IsCut, ring.Arcs, ring.Body), i, ordered[1..^1], null);
        List<ProfileArc> all = [.. drawn.Arcs ?? [], .. arcs.Select(a => new ProfileArc(i + (rising ? a.From : path.Count - 2 - a.From), a.Mid))];
        return new RevolveProfile(drawn.Name, drawn.Points, drawn.IsCut, all.Count > 0 ? all : null, drawn.Body);
    }

    private static void Swap(List<RecipeOperation> operations, RevolveProfile old, RevolveProfile replacement) =>
        operations[operations.IndexOf(old)] = replacement;

    private static RevolveProfile? Body(List<RecipeOperation> operations, params string[] names) =>
        operations.OfType<RevolveProfile>().FirstOrDefault(p => names.Contains(p.Name));
}
