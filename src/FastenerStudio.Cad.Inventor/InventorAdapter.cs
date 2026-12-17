using System.Globalization;
using System.Runtime.InteropServices;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Preview;
using FastenerStudio.Core.Recipes;
using Inventor;
using Directory = System.IO.Directory;
using File = System.IO.File;
using FileAttributes = System.IO.FileAttributes;
using IOPath = System.IO.Path;
using RecipeMate = FastenerStudio.Core.Recipes.MateReference;
using RecipeThread = FastenerStudio.Core.Recipes.ThreadFeature;

namespace FastenerStudio.Cad.Inventor;

/// <summary>
/// Autodesk Inventor over COM. Not thread-safe: call from one thread (the app runs it on a dedicated STA
/// thread). Inventor's API works in centimetres; recipes are in millimetres. Sketches are placed on the
/// origin work planes and share their end points, so nothing depends on snapping or screen selection.
/// Nothing is saved automatically.
/// </summary>
public sealed class InventorAdapter : ICadAdapter
{
    private const string ProgId = "Inventor.Application";

    // Origin work planes and axes, in every language: planes 1 = YZ, 2 = XZ, 3 = XY; axes 1 = X, 2 = Y, 3 = Z
    private const int YzPlane = 1;
    private const int XyPlane = 3;
    private const int YAxis = 2;
    private const int ZAxis = 3;

    private const string IsoThreads = "ISO Metric profile";
    private const double EdgeToleranceCm = 1e-6;
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(3);

    // Documents this adapter built (by Inventor's document id), so only these can be saved or closed.
    // No COM references are held between calls.
    private readonly Dictionary<string, string> _built = new(StringComparer.Ordinal); // id -> title

    public string Name => "Inventor";

    public string PartExtension => ".ipt";

    /// <summary>Weldment profiles are SOLIDWORKS library parts; Inventor's frame generator has its own.</summary>
    public bool SupportsProfiles => false;

    /// <summary>Inventor's API only adds its thread feature (shown as texture).</summary>
    public bool SupportsModelledThreads => false;

    public CadConnectionInfo GetStatus()
    {
        if (Type.GetTypeFromProgID(ProgId) is null)
        {
            return new CadConnectionInfo(false, Name, null, "Inventor is not installed.");
        }

        try
        {
            return Session("status", () =>
            {
                var app = Attach(startIfNotRunning: false);
                return app is null ? new CadConnectionInfo(false, Name, null, "Inventor is not running.") : Connected(app);
            });
        }
        catch (CadException ex)
        {
            return new CadConnectionInfo(false, Name, null, ex.Message);
        }
    }

    public CadConnectionInfo Connect() => Session("connect", () =>
        Connected(Attach(startIfNotRunning: true) ?? throw new CadException("connect", "Inventor did not start.")));

    /// <summary>The useful materials under Inventor's names; while it is running, only those its libraries hold.</summary>
    public IReadOnlyList<CadMaterial> Materials()
    {
        var all = InventorMaterials.Useful.Select(n => new CadMaterial(n, InventorMaterials.For(n).Name)).ToList();
        try
        {
            return Session("materials", () =>
            {
                if (Attach(startIfNotRunning: false) is not { } app)
                {
                    return all;
                }

                var held = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (AssetLibrary library in app.AssetLibraries)
                {
                    foreach (Asset asset in library.MaterialAssets)
                    {
                        held.Add(asset.DisplayName);
                    }
                }

                return all.Where(m => held.Contains(m.Label)).ToList();
            });
        }
        catch (CadException)
        {
            return all;
        }
    }

    public CadBuildResult Build(PartRecipe recipe) => Session("build", () => BuildInSession(recipe));

    public CadSaveResult Save(string documentTitle, string path, bool overwrite) =>
        Session("save", () => SaveInSession(documentTitle, path, overwrite));

    public bool IsOpen(string path) => Session("check open files", () =>
        Attach(startIfNotRunning: false) is { } app && OpenAt(app, IOPath.GetFullPath(path)) is not null);

    public void Close(string documentTitle) => Session("close", () =>
    {
        // Only documents this adapter built: never one the user opened or made.
        var app = Attach(startIfNotRunning: false);
        if (app is not null && FindBuilt(app, documentTitle) is { } document)
        {
            var id = document.InternalName;
            document.Close(SkipSave: true);
            _built.Remove(id);
        }

        return true;
    });

    public CadMemberTest TestWeldmentProfile(string path) =>
        throw new CadException("test structural member", "Weldment profiles can only be made in SOLIDWORKS.");

    public PreviewMesh GetMesh(string documentTitle) =>
        throw new CadException("mesh", "The Inventor adapter has no preview mesh.");

    private CadConnectionInfo Connected(Application app)
    {
        var version = app.SoftwareVersion.DisplayVersion;
        return new CadConnectionInfo(true, Name, version, $"Connected to Inventor {version}");
    }

    private static Application? Attach(bool startIfNotRunning)
    {
        var app = ComInterop.GetActiveObject(ProgId) as Application;

        // A hidden Inventor (left by another program) would build where nobody can see: only show it when
        // the user asks to connect.
        if (!startIfNotRunning)
        {
            return app is { Visible: true } ? app : null;
        }

        if (app is null)
        {
            var type = Type.GetTypeFromProgID(ProgId)
                ?? throw new CadException("connect", "Inventor is not installed (Inventor.Application is not registered).");
            app = Activator.CreateInstance(type) as Application;
            if (app is null)
            {
                return null;
            }
        }

        app.Visible = true;
        var deadline = DateTime.UtcNow + StartupTimeout;
        while (!app.Ready && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(500);
        }

        return app;
    }

    /// <summary>
    /// Runs one operation and then drops every COM reference it created. The work must return plain data
    /// only. COM failures (including Inventor being closed part way) become <see cref="CadException"/>.
    /// </summary>
    private static T Session<T>(string step, Func<T> work)
    {
        try
        {
            return work();
        }
        catch (Exception ex) when (ex is COMException or InvalidComObjectException or ArgumentException)
        {
            throw new CadException(step, Explain(ex), ex);
        }
        finally
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
    }

    private static string Explain(Exception ex) =>
        ex is InvalidComObjectException
        || unchecked((uint)ex.HResult) is 0x80010108 or 0x80010007 or 0x80010012 or 0x800706BA or 0x800706BE
            ? "Inventor was closed or stopped responding."
            : $"Inventor reported an error: {ex.Message}";

    // ---------------------------------------------------------------- building

    /// <summary>What the steps of one build share.</summary>
    private sealed record Part(Application App, PartDocument Document, PartComponentDefinition Definition, List<string> Warnings)
    {
        public TransientGeometry Geometry => App.TransientGeometry;

        public Point Point(double x, double y, double z) => Geometry.CreatePoint(x / 10, y / 10, z / 10);
    }

    private CadBuildResult BuildInSession(PartRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        var problems = recipe.Validate();
        if (problems.Count > 0)
        {
            throw new CadException("validate", string.Join(" ", problems));
        }

        if (recipe.ExpectedSketch is not null)
        {
            throw new CadException("build", "Weldment profiles can only be made in SOLIDWORKS.");
        }

        var app = Attach(startIfNotRunning: false)
            ?? throw new CadException("connect", "Inventor is not running. Connect first.");

        var step = "new part from template";
        string? title = null;
        var silent = app.SilentOperation;
        try
        {
            app.SilentOperation = true; // no dialogs while the program drives
            var template = app.FileManager.GetTemplateFile(DocumentTypeEnum.kPartDocumentObject,
                SystemOfMeasureEnum.kMetricSystemOfMeasure);
            var document = (PartDocument)app.Documents.Add(DocumentTypeEnum.kPartDocumentObject, template, true);

            // Ours from the start, so a batch can close it if a later step fails.
            title = NameDocument(app, document, recipe.FileStem);
            _built[document.InternalName] = title;

            var part = new Part(app, document, document.ComponentDefinition, []);
            var mates = new List<string>();
            foreach (var op in recipe.Operations)
            {
                step = op.Name;
                switch (op)
                {
                    case RevolveProfile revolve:
                        Revolve(part, revolve, recipe.Axis);
                        break;
                    case ExtrudeProfile extrude:
                        Extrude(part, extrude.Name, extrude.IsCut, extrude.ZStart, extrude.ZEnd,
                            sketch => DrawPolygon(part, sketch, extrude));
                        break;
                    case ExtrudeSketch sketched:
                        Extrude(part, sketched.Name, false, 0, sketched.Depth, sketch => DrawLoops(part, sketch, sketched.Loops));
                        break;
                    case RecipeThread thread:
                        AddThread(part, thread);
                        break;
                    case RecipeMate mate:
                        if (AddMate(part, mate, recipe.Axis))
                        {
                            mates.Add(mate.Name);
                        }

                        break;
                    default:
                        throw new CadException(op.Name, $"'{op.GetType().Name}' is not supported by the Inventor adapter yet.");
                }
            }

            step = "iProperties";
            WriteProperties(part, recipe.Properties);

            if (recipe.Material is { } material)
            {
                step = "material";
                ApplyMaterial(part, material);
            }

            step = "update";
            document.Update();
            ShowIsometric(app);

            step = "measure";
            var measured = Measure(part.Definition);
            if (measured is null)
            {
                part.Warnings.Add("The part has no solid body.");
            }

            var tree = new List<string>();
            foreach (PartFeature feature in part.Definition.Features)
            {
                tree.Add(feature.Name);
            }

            tree.AddRange(mates.Select(m => $"iMate {m}"));
            return new CadBuildResult(title, measured, part.Warnings, tree);
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidCastException)
        {
            throw new CadException(step, Explain(ex), ex) { DocumentTitle = title };
        }
        catch (CadException ex) when (ex.DocumentTitle is null && title is not null)
        {
            throw new CadException(ex.Step, ex.Message, ex) { DocumentTitle = title };
        }
        finally
        {
            app.SilentOperation = silent;
        }
    }

    /// <summary>Titles a new part with its file name, so "Save" offers the right name. A repeat gets " (2)".</summary>
    private static string NameDocument(Application app, PartDocument document, string? stem)
    {
        if (string.IsNullOrEmpty(stem))
        {
            return document.DisplayName;
        }

        static string Bare(string name) => name.EndsWith(".ipt", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Document open in app.Documents)
        {
            taken.Add(Bare(open.DisplayName));
        }

        var name = stem;
        for (var n = 2; taken.Contains(name) && n < 100; n++)
        {
            name = $"{stem} ({n})";
        }

        document.DisplayName = name;
        return document.DisplayName;
    }

    /// <summary>A model point in sketch coordinates.</summary>
    private static Point2d At(Part part, PlanarSketch sketch, double x, double y, double z) =>
        sketch.ModelToSketchSpace(part.Point(x, y, z));

    /// <summary>Sketches the (Z, R) profile on a plane holding the part axis and revolves it 360° about that axis.</summary>
    private static void Revolve(Part part, RevolveProfile op, PartAxis axis)
    {
        var sketch = part.Definition.Sketches.Add(part.Definition.WorkPlanes[axis == PartAxis.Z ? YzPlane : XyPlane], false);
        Point2d Map(ProfilePoint p) => axis == PartAxis.Z
            ? At(part, sketch, 0, p.R, p.Z)
            : At(part, sketch, p.R, p.Z, 0);

        var corners = op.Points.Select(p => sketch.SketchPoints.Add(Map(p), false)).ToList();
        for (var i = 0; i < corners.Count; i++)
        {
            var from = corners[i];
            var to = corners[(i + 1) % corners.Count];
            if (op.Arcs?.FirstOrDefault(a => a.Index == i) is { } arc)
            {
                sketch.SketchArcs.AddByThreePoints(from, Map(arc.Mid), to);
            }
            else
            {
                sketch.SketchLines.AddByTwoPoints(from, to);
            }
        }

        var profile = sketch.Profiles.AddForSolid();
        var features = part.Definition.Features.RevolveFeatures;
        var feature = features.AddFull(profile, part.Definition.WorkAxes[axis == PartAxis.Z ? ZAxis : YAxis],
            Operation(part, op.IsCut, op.Body is not null));
        TryRename(() => feature.Name = op.Name);
        TryRename(() => sketch.Name = $"{op.Name} Sketch");

        if (op.Body is { } style)
        {
            StyleBody(part, feature, op.Name, style);
        }
    }

    private static PartFeatureOperationEnum Operation(Part part, bool isCut, bool separateBody) =>
        isCut ? PartFeatureOperationEnum.kCutOperation
        : separateBody || part.Definition.SurfaceBodies.Count == 0 ? PartFeatureOperationEnum.kNewBodyOperation
        : PartFeatureOperationEnum.kJoinOperation;

    /// <summary>A sketch on the XY plane (or one parallel to it at zStart), extruded to zEnd.</summary>
    private static void Extrude(Part part, string name, bool isCut, double zStart, double zEnd, Action<PlanarSketch> draw)
    {
        var plane = part.Definition.WorkPlanes[XyPlane];
        if (Math.Abs(zStart) > 1e-9)
        {
            plane = part.Definition.WorkPlanes.AddByPlaneAndOffset(plane, zStart / 10);
            plane.Visible = false;
            TryRename(() => plane.Name = $"{name} Plane");
        }

        var sketch = part.Definition.Sketches.Add(plane, false);
        draw(sketch);
        var profile = sketch.Profiles.AddForSolid();
        var definition = part.Definition.Features.ExtrudeFeatures.CreateExtrudeDefinition(profile, Operation(part, isCut, false));
        var normalUp = sketch.PlanarEntityGeometry.Normal.Z > 0;
        definition.SetDistanceExtent(Math.Abs(zEnd - zStart) / 10, (zEnd > zStart) == normalUp
            ? PartFeatureExtentDirectionEnum.kPositiveExtentDirection
            : PartFeatureExtentDirectionEnum.kNegativeExtentDirection);
        var feature = part.Definition.Features.ExtrudeFeatures.Add(definition);
        TryRename(() => feature.Name = name);
        TryRename(() => sketch.Name = $"{name} Sketch");
    }

    private static void DrawPolygon(Part part, PlanarSketch sketch, ExtrudeProfile op)
    {
        var corners = op.Points.Select(p => sketch.SketchPoints.Add(At(part, sketch, p.X, p.Y, op.ZStart), false)).ToList();
        for (var i = 0; i < corners.Count; i++)
        {
            sketch.SketchLines.AddByTwoPoints(corners[i], corners[(i + 1) % corners.Count]);
        }

        if (op.HoleRadiusMm > 0)
        {
            sketch.SketchCircles.AddByCenterRadius(At(part, sketch, 0, 0, op.ZStart), op.HoleRadiusMm / 10);
        }
    }

    /// <summary>Lines, arcs and circles on the XY plane; curves that meet share the point, closing each loop.</summary>
    private static void DrawLoops(Part part, PlanarSketch sketch, IReadOnlyList<SketchLoop> loops)
    {
        Point2d Map(PlanePoint p) => At(part, sketch, p.X, p.Y, 0);
        foreach (var loop in loops)
        {
            var corners = new List<(PlanePoint At, SketchPoint Point)>();
            SketchPoint Corner(PlanePoint p)
            {
                var found = corners.FindIndex(c => Math.Abs(c.At.X - p.X) < 1e-7 && Math.Abs(c.At.Y - p.Y) < 1e-7);
                if (found >= 0)
                {
                    return corners[found].Point;
                }

                var point = sketch.SketchPoints.Add(Map(p), false);
                corners.Add((p, point));
                return point;
            }

            foreach (var curve in loop.Curves)
            {
                switch (curve)
                {
                    case SketchCircleCurve circle:
                        sketch.SketchCircles.AddByCenterRadius(Map(circle.Centre), circle.Radius / 10);
                        break;
                    case SketchArcCurve arc:
                        sketch.SketchArcs.AddByThreePoints(Corner(arc.From), Map(arc.Mid), Corner(arc.To));
                        break;
                    case SketchLineCurve line:
                        sketch.SketchLines.AddByTwoPoints(Corner(line.From), Corner(line.To));
                        break;
                    default:
                        throw new CadException("sketch", "Unknown sketch curve.");
                }
            }
        }
    }

    /// <summary>
    /// Inventor's API has no modelled thread, so every thread is its thread feature (shown as texture, and
    /// called out in drawings). It only knows the sizes and pitches in its thread table.
    /// </summary>
    private static void AddThread(Part part, RecipeThread op)
    {
        if (op.Kind == ThreadKind.Modelled)
        {
            part.Warnings.Add("Inventor can't model a thread through its API, so this part has a cosmetic thread.");
        }

        var designation = $"{op.SizeLabel}x{op.PitchMm.ToString("0.###", CultureInfo.InvariantCulture)}";
        var edge = FindCircularEdge(part.Definition, op.DiameterMm / 2, op.StartZ, PartAxis.Z);
        var face = edge is null ? null : CylinderBeside(edge, op.DiameterMm / 2);
        if (edge is null || face is null)
        {
            part.Warnings.Add($"Thread {designation} not added: no edge of diameter {op.DiameterMm} mm at z = {op.StartZ} mm.");
            return;
        }

        var threads = part.Definition.Features.ThreadFeatures;
        try
        {
            var info = threads.CreateStandardThreadInfo(!op.External, !op.LeftHanded, IsoThreads, designation,
                op.External ? "6g" : "6H");
            var depth = op.LengthMm / 10;
            var full = op.LengthMm >= HeightMm(face) - 1e-3;
            var feature = threads.Add(face, edge, (ThreadInfo)info, false, full,
                full ? Type.Missing : depth, full ? Type.Missing : 0.0);
            TryRename(() => feature.Name = op.Name);
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            part.Warnings.Add($"Thread {designation} not added: it isn't in Inventor's thread table. The cylinder is left plain.");
        }
    }

    private static double HeightMm(Face face)
    {
        var box = face.Evaluator.RangeBox;
        return (box.MaxPoint.Z - box.MinPoint.Z) * 10;
    }

    private static Face? CylinderBeside(Edge edge, double radiusMm)
    {
        foreach (Face face in edge.Faces)
        {
            if (face.SurfaceType == SurfaceTypeEnum.kCylinderSurface && face.Geometry is Cylinder cylinder
                && Math.Abs(cylinder.Radius - (radiusMm / 10)) < EdgeToleranceCm)
            {
                return face;
            }
        }

        return null;
    }

    /// <summary>The circular edge of that radius about the part axis whose centre is at zMm (within
    /// <paramref name="withinMm"/>; any distance when null, nearest wins).</summary>
    private static Edge? FindCircularEdge(PartComponentDefinition definition, double radiusMm, double alongMm, PartAxis axis,
        double? withinMm = null)
    {
        Edge? best = null;
        var bestDistance = withinMm is { } within ? within / 10 : double.MaxValue;
        foreach (SurfaceBody body in definition.SurfaceBodies)
        {
            foreach (Edge edge in body.Edges)
            {
                if (edge.GeometryType != CurveTypeEnum.kCircleCurve || edge.Geometry is not Circle circle
                    || Math.Abs(circle.Radius - (radiusMm / 10)) > EdgeToleranceCm)
                {
                    continue;
                }

                var c = circle.Center;
                var (along, offA, offB) = axis == PartAxis.Z ? (c.Z, c.X, c.Y) : (c.Y, c.X, c.Z);
                var distance = Math.Abs(along - (alongMm / 10));
                if (Math.Abs(offA) < EdgeToleranceCm && Math.Abs(offB) < EdgeToleranceCm && distance <= bestDistance)
                {
                    bestDistance = distance;
                    best = edge;
                }
            }
        }

        return best;
    }

    /// <summary>Faces of the solid that are cylinders of this radius, or flat and square to the axis at this height.</summary>
    private static Face? FindFace(PartComponentDefinition definition, double? cylinderRadiusMm, double? flatAtMm, PartAxis axis)
    {
        Face? best = null;
        var bestArea = 0.0;
        foreach (SurfaceBody body in definition.SurfaceBodies)
        {
            foreach (Face face in body.Faces)
            {
                bool match;
                if (cylinderRadiusMm is { } r)
                {
                    match = face.SurfaceType == SurfaceTypeEnum.kCylinderSurface && face.Geometry is Cylinder cylinder
                        && Math.Abs(cylinder.Radius - (r / 10)) < EdgeToleranceCm;
                }
                else
                {
                    var box = face.Evaluator.RangeBox;
                    var (low, high) = axis == PartAxis.Z ? (box.MinPoint.Z, box.MaxPoint.Z) : (box.MinPoint.Y, box.MaxPoint.Y);
                    match = face.SurfaceType == SurfaceTypeEnum.kPlaneSurface && flatAtMm is { } at
                        && Math.Abs(low - (at / 10)) < 1e-5 && Math.Abs(high - (at / 10)) < 1e-5;
                }

                if (match && face.Evaluator.Area > bestArea)
                {
                    bestArea = face.Evaluator.Area;
                    best = face;
                }
            }
        }

        return best;
    }

    /// <summary>
    /// The mate reference as an iMate: an Insert on the circular edge where the cylinder meets the seating
    /// face; where there is no such edge, a composite of a face mate and an axis mate. Never stops a build.
    /// </summary>
    private static bool AddMate(Part part, RecipeMate op, PartAxis axis)
    {
        try
        {
            var mates = part.Definition.iMateDefinitions;
            if (op.SeatingFaceZ is { } seat
                && FindCircularEdge(part.Definition, op.CylinderRadiusMm, seat, axis, withinMm: 1e-3) is { } edge)
            {
                mates.AddInsertiMateDefinition(edge, op.SeatingAlignment == MateAlignment.AntiAligned, 0.0, Type.Missing, op.Name);
                return true;
            }

            var cylinder = FindFace(part.Definition, op.CylinderRadiusMm, null, axis);
            if (cylinder is null)
            {
                part.Warnings.Add($"iMate '{op.Name}' skipped: no cylindrical face of radius {op.CylinderRadiusMm} mm.");
                return false;
            }

            var face = op.SeatingFaceZ is { } z ? FindFace(part.Definition, null, z, axis) : null;
            if (face is null)
            {
                mates.AddMateiMateDefinition(cylinder, 0.0, InferredTypeEnum.kInferredLine, Type.Missing, op.Name);
                if (op.SeatingFaceZ is not null)
                {
                    part.Warnings.Add($"iMate '{op.Name}': no flat seating face found, so it aligns the axis only.");
                }

                return true;
            }

            var both = part.App.TransientObjects.CreateObjectCollection();
            var axisMate = mates.AddMateiMateDefinition(cylinder, 0.0, InferredTypeEnum.kInferredLine, Type.Missing, $"{op.Name} axis");
            var faceMate = mates.AddMateiMateDefinition(face, 0.0, InferredTypeEnum.kNoInference, Type.Missing, $"{op.Name} face");
            both.Add(op.CylinderFirst ? axisMate : faceMate);
            both.Add(op.CylinderFirst ? faceMate : axisMate);
            mates.AddCompositeiMateDefinition(both, op.Name);
            return true;
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            part.Warnings.Add($"iMate '{op.Name}' failed: {ex.Message}");
            return false;
        }
    }

    private static void WriteProperties(Part part, IReadOnlyDictionary<string, string> properties)
    {
        var custom = part.Document.PropertySets["Inventor User Defined Properties"];
        var design = part.Document.PropertySets["Design Tracking Properties"];
        foreach (var (name, value) in properties)
        {
            try
            {
                custom.Add(value, name);

                // Also in Inventor's own fields, which drawings and BOMs read
                if (name == "Description")
                {
                    design["Description"].Value = value;
                }
                else if (name == "PartNo")
                {
                    design["Part Number"].Value = value;
                }
            }
            catch (Exception ex) when (ex is COMException or ArgumentException)
            {
                part.Warnings.Add($"iProperty '{name}' was not written: {ex.Message}");
            }
        }
    }

    private static void ApplyMaterial(Part part, string material)
    {
        var (name, substitute) = InventorMaterials.For(material);
        try
        {
            if (FindMaterial(part.App, name) is not { } found)
            {
                part.Warnings.Add($"Material \"{name}\" isn't in Inventor's material libraries, so no material was applied.");
                return;
            }

            part.Document.ActiveMaterial = InDocument(part.Document, name) ?? found.CopyTo(part.Document);
            if (substitute)
            {
                part.Warnings.Add($"Inventor has no \"{material}\": used \"{name}\" instead.");
            }
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            part.Warnings.Add($"Material \"{name}\" could not be applied: {ex.Message}");
        }
    }

    private static Asset? FindMaterial(Application app, string name)
    {
        foreach (AssetLibrary library in app.AssetLibraries)
        {
            foreach (Asset asset in library.MaterialAssets)
            {
                if (string.Equals(asset.DisplayName, name, StringComparison.OrdinalIgnoreCase))
                {
                    return asset;
                }
            }
        }

        return null;
    }

    private static Asset? InDocument(PartDocument document, string name)
    {
        foreach (Asset asset in document.MaterialAssets)
        {
            if (string.Equals(asset.DisplayName, name, StringComparison.OrdinalIgnoreCase))
            {
                return asset;
            }
        }

        return null;
    }

    /// <summary>Colour for a feature that made its own body. An Inventor part has one material, so the body
    /// keeps the part's.</summary>
    private static void StyleBody(Part part, RevolveFeature feature, string name, SeparateBody style)
    {
        try
        {
            var colour = part.Document.Assets.Add(AssetTypeEnum.kAssetTypeAppearance, "Generic",
                $"FastenerStudio {name}", $"FastenerStudio {name}");
            ((ColorAssetValue)colour["generic_diffuse"]).Value = part.App.TransientObjects.CreateColor(
                (byte)(style.Red * 255), (byte)(style.Green * 255), (byte)(style.Blue * 255));
            feature.Appearance = colour;
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            part.Warnings.Add($"The {name} colour could not be applied: {ex.Message}");
        }

        if (style.Material is { } material)
        {
            part.Warnings.Add($"An Inventor part has one material, so the {name} isn't \"{material}\" (mass reads slightly high).");
        }
    }

    private static MeasuredGeometry? Measure(PartComponentDefinition definition)
    {
        var bodies = 0;
        var shells = 0;
        double[] low = [double.MaxValue, double.MaxValue, double.MaxValue];
        double[] high = [double.MinValue, double.MinValue, double.MinValue];
        foreach (SurfaceBody body in definition.SurfaceBodies)
        {
            if (!body.IsSolid)
            {
                continue;
            }

            bodies++;
            shells += body.FaceShells.Count;
            var box = body.PreciseRangeBox;
            double[] min = [box.MinPoint.X, box.MinPoint.Y, box.MinPoint.Z];
            double[] max = [box.MaxPoint.X, box.MaxPoint.Y, box.MaxPoint.Z];
            for (var i = 0; i < 3; i++)
            {
                low[i] = Math.Min(low[i], min[i] * 10);
                high[i] = Math.Max(high[i], max[i] * 10);
            }
        }

        if (bodies == 0)
        {
            return null;
        }

        var mass = definition.MassProperties;
        mass.Accuracy = MassPropertiesAccuracyEnum.k_VeryHigh;
        return new MeasuredGeometry(mass.Volume * 1000,
            new Box3(low[0], low[1], low[2], high[0], high[1], high[2]), bodies, shells);
    }

    private static void ShowIsometric(Application app)
    {
        try
        {
            var camera = app.ActiveView.Camera;
            camera.ViewOrientationType = ViewOrientationTypeEnum.kIsoTopRightViewOrientation;
            camera.Fit();
            camera.Apply();
        }
        catch (COMException)
        {
            // Only the view: the part is built.
        }
    }

    private static void TryRename(Action rename)
    {
        try
        {
            rename();
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            // Inventor keeps its own name.
        }
    }

    // ---------------------------------------------------------------- saving

    private CadSaveResult SaveInSession(string documentTitle, string path, bool overwrite)
    {
        var app = Attach(startIfNotRunning: false);
        if (app is null)
        {
            return new(CadSaveStatus.Failed, "Inventor is not running.");
        }

        if (FindBuilt(app, documentTitle) is not { } document)
        {
            return new(CadSaveStatus.NotFound, $"'{documentTitle}' is no longer open in Inventor.");
        }

        var fullPath = IOPath.GetFullPath(path);
        var folder = IOPath.GetDirectoryName(fullPath);
        var fileName = IOPath.GetFileName(fullPath);
        if (folder is null || !Directory.Exists(folder))
        {
            return new(CadSaveStatus.Failed, $"Folder not found: {folder}");
        }

        if (File.Exists(fullPath))
        {
            // Vault files are read-only while checked in: never touch them.
            if ((File.GetAttributes(fullPath) & FileAttributes.ReadOnly) != 0)
            {
                return new(CadSaveStatus.ReadOnly, $"{fileName} in {folder} is read-only (checked in to a vault?). The part is left open, unsaved.");
            }

            if (OpenAt(app, fullPath) is { } open && open.InternalName != document.InternalName)
            {
                return new(CadSaveStatus.OpenInCad, $"{fileName} is already open in Inventor: close it to replace it. The new part is left open, unsaved.");
            }

            if (!overwrite)
            {
                return new(CadSaveStatus.Exists, $"{fileName} already exists in {folder}. Overwrite it?");
            }
        }

        var silent = app.SilentOperation;
        try
        {
            app.SilentOperation = true;
            var id = document.InternalName;
            document.SaveAs(fullPath, false);
            _built.Remove(id);
            var title = document.DisplayName;
            _built[document.InternalName] = title;
            return new(CadSaveStatus.Saved, $"Saved {fullPath}", fullPath, title);
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            return new(CadSaveStatus.Failed, $"Save failed: {ex.Message}");
        }
        finally
        {
            app.SilentOperation = silent;
        }
    }

    private static Document? OpenAt(Application app, string fullPath)
    {
        foreach (Document document in app.Documents)
        {
            if (string.Equals(document.FullFileName, fullPath, StringComparison.OrdinalIgnoreCase))
            {
                return document;
            }
        }

        return null;
    }

    /// <summary>The open document this adapter built with that title, or null if it has been closed.</summary>
    private Document? FindBuilt(Application app, string title)
    {
        foreach (Document document in app.Documents)
        {
            if (document.DisplayName == title && _built.ContainsKey(document.InternalName))
            {
                return document;
            }
        }

        return null;
    }
}
