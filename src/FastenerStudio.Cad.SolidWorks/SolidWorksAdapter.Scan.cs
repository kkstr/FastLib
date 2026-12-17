using FastenerStudio.Core.Cad;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace FastenerStudio.Cad.SolidWorks;

// Reading an open assembly, for finding the bearings in it. Nothing is changed, saved or resolved.
public sealed partial class SolidWorksAdapter
{
    private const int MostFaces = 600; // a part with more is no bearing, and slow to read
    private const int MostPartsMeasuredTogether = 12;
    private const double RoundToleranceMm = 0.05;
    private static readonly string[] ScannedProperties = ["Designation", "Supplier"];

    public bool SupportsAssemblyScan => true;

    public bool SupportsBearingInternals => true;

    public bool SupportsGearTeeth => true;

    public AssemblyScan ScanAssembly() => Session("scan assembly", () =>
    {
        var app = Attach(startIfNotRunning: false)
            ?? throw new CadException("scan assembly", NotRunningMessage());
        if (app.ActiveDoc is not ModelDoc2 model || model.GetType() != (int)swDocumentTypes_e.swDocASSEMBLY)
        {
            throw new CadException("scan assembly", "Open an assembly in SOLIDWORKS and make it the window in front, then scan again.");
        }

        var root = (Component2)model.ConfigurationManager.ActiveConfiguration.GetRootComponent3(true);
        var reader = new AssemblyReader();
        var components = reader.Children(root);
        var warnings = new List<string>();
        if (reader.Unread > 0)
        {
            warnings.Add($"{reader.Unread} lightweight or unloaded component(s) could only be checked by name. Resolve them and scan again.");
        }

        return new AssemblyScan(model.GetTitle(), components, warnings);
    });

    private sealed class AssemblyReader
    {
        // A part's size is the same wherever it is used
        private readonly Dictionary<string, RoundSize?> _sizes = new(StringComparer.OrdinalIgnoreCase);

        public int Unread { get; private set; }

        public List<ScannedComponent> Children(Component2 parent) =>
            [.. Present(parent).Select(Read)];

        private static IEnumerable<Component2> Present(Component2 parent) =>
            (parent.GetChildren() as object[] ?? []).Cast<Component2>().Where(c => !c.IsSuppressed());

        private static IEnumerable<Component2> Leaves(Component2 component)
        {
            var children = Present(component).ToList();
            return children.Count == 0 ? [component] : children.SelectMany(Leaves);
        }

        private ScannedComponent Read(Component2 component)
        {
            var name = component.Name2.Split('/')[^1];
            var path = component.GetPathName();
            var file = System.IO.Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrEmpty(file))
            {
                file = name;
            }

            var properties = new Dictionary<string, string>();
            if (component.GetModelDoc2() is ModelDoc2 document)
            {
                foreach (var property in ScannedProperties)
                {
                    var value = Property(document, component.ReferencedConfiguration, property);
                    if (value.Length > 0)
                    {
                        properties[property] = value;
                    }
                }
            }
            else
            {
                Unread++;
            }

            var children = Children(component);
            RoundSize? size;
            if (children.Count == 0)
            {
                var key = $"{path}|{component.ReferencedConfiguration}|{(path.Length == 0 ? name : "")}";
                if (!_sizes.TryGetValue(key, out size))
                {
                    _sizes[key] = size = Measure([component]);
                }
            }
            else
            {
                var leaves = Leaves(component).Take(MostPartsMeasuredTogether + 1).ToList();
                size = leaves.Count > MostPartsMeasuredTogether ? null : Measure(leaves);
            }

            return new ScannedComponent(name, file, properties, size, children);
        }

        private static string Property(ModelDoc2 document, string configuration, string name)
        {
            foreach (var scope in new[] { configuration, "" })
            {
                document.Extension.CustomPropertyManager[scope].Get4(name, false, out _, out var resolved);
                if (!string.IsNullOrWhiteSpace(resolved))
                {
                    return resolved.Trim();
                }
            }

            return "";
        }

        /// <summary>Size of these parts together when they are round about one axis with a bore through it,
        /// in assembly space; otherwise null.</summary>
        private static RoundSize? Measure(IReadOnlyList<Component2> parts)
        {
            var bodies = new List<(Body2 Body, double[] Transform)>();
            foreach (var part in parts)
            {
                if (part.Transform2 is not MathTransform transform
                    || part.GetBodies3((int)swBodyType_e.swSolidBody, out _) is not object[] found)
                {
                    continue;
                }

                var array = (double[])transform.ArrayData;
                bodies.AddRange(found.Cast<Body2>().Select(b => (b, array)));
            }

            if (bodies.Count == 0 || bodies.Sum(b => b.Body.GetFaceCount()) > MostFaces)
            {
                return null;
            }

            var cylinders = new List<(Vector Point, Vector Axis, double Radius)>();
            foreach (var (body, transform) in bodies)
            {
                foreach (var face in (body.GetFaces() as object[] ?? []).Cast<Face2>())
                {
                    if (face.GetSurface() is Surface surface && surface.IsCylinder())
                    {
                        var p = (double[])surface.CylinderParams;
                        cylinders.Add((
                            Vector.Move(transform, new(p[0], p[1], p[2])),
                            Vector.Turn(transform, new(p[3], p[4], p[5])).Unit(),
                            p[6]));
                    }
                }
            }

            if (cylinders.Count == 0)
            {
                return null;
            }

            var (origin, axis, radius) = cylinders.MaxBy(c => c.Radius);
            var bore = cylinders
                .Where(c => Math.Abs(c.Axis.Dot(axis)) > 0.99999 && (c.Point - origin).Off(axis).Length < 1e-6)
                .Min(c => c.Radius);
            if (bore > radius - 1e-6)
            {
                return null;
            }

            double Reach(Vector direction)
            {
                var furthest = double.MinValue;
                foreach (var (body, transform) in bodies)
                {
                    var local = Vector.TurnBack(transform, direction);
                    if (!body.GetExtremePoint(local.X, local.Y, local.Z, out var x, out var y, out var z))
                    {
                        return double.NaN;
                    }

                    furthest = Math.Max(furthest, (Vector.Move(transform, new(x, y, z)) - origin).Dot(direction));
                }

                return furthest;
            }

            var side = (Math.Abs(axis.X) < 0.9 ? new Vector(1, 0, 0) : new Vector(0, 1, 0)).Off(axis).Unit();
            var other = axis.Cross(side);
            var round = new[] { side, side * -1, other, other * -1 }
                .All(d => Math.Abs(Reach(d) - radius) <= RoundToleranceMm / 1000);
            var width = Reach(axis) + Reach(axis * -1);
            return round && width > 0
                ? new RoundSize(Math.Round(bore * 2000, 3), Math.Round(radius * 2000, 3), Math.Round(width * 1000, 3))
                : null;
        }
    }

    /// <summary>Just enough vector arithmetic. A SOLIDWORKS transform's array is a rotation by columns, then
    /// the translation.</summary>
    private readonly record struct Vector(double X, double Y, double Z)
    {
        public static Vector operator -(Vector a, Vector b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        public static Vector operator *(Vector a, double k) => new(a.X * k, a.Y * k, a.Z * k);

        public static Vector Turn(double[] t, Vector v) => new(
            (v.X * t[0]) + (v.Y * t[3]) + (v.Z * t[6]),
            (v.X * t[1]) + (v.Y * t[4]) + (v.Z * t[7]),
            (v.X * t[2]) + (v.Y * t[5]) + (v.Z * t[8]));

        public static Vector TurnBack(double[] t, Vector v) => new(
            (v.X * t[0]) + (v.Y * t[1]) + (v.Z * t[2]),
            (v.X * t[3]) + (v.Y * t[4]) + (v.Z * t[5]),
            (v.X * t[6]) + (v.Y * t[7]) + (v.Z * t[8]));

        public static Vector Move(double[] t, Vector p)
        {
            var turned = Turn(t, p);
            return new(turned.X + t[9], turned.Y + t[10], turned.Z + t[11]);
        }

        public double Dot(Vector o) => (X * o.X) + (Y * o.Y) + (Z * o.Z);

        public Vector Cross(Vector o) => new((Y * o.Z) - (Z * o.Y), (Z * o.X) - (X * o.Z), (X * o.Y) - (Y * o.X));

        public double Length => Math.Sqrt(Dot(this));

        public Vector Unit() => this * (1 / Length);

        /// <summary>The part of this vector square to the unit vector given.</summary>
        public Vector Off(Vector axis) => this - (axis * Dot(axis));
    }
}
