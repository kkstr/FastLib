using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using FastenerStudio.Core;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Preview;
using FastenerStudio.Core.Recipes;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swcommands;
using SolidWorks.Interop.swconst;
using RecipeMateReference = FastenerStudio.Core.Recipes.MateReference;

namespace FastenerStudio.Cad.SolidWorks;

/// <summary>
/// SOLIDWORKS over COM. Not thread-safe: call from one thread (the app runs it on a dedicated STA thread).
/// Lessons from the VBA macros (docs/vba-porting-notes.md) apply: API units are metres, base planes are
/// found by feature order, sketches use AddToDB with coincident ends merged explicitly, nothing is
/// selected by screen coordinates, and nothing is saved automatically.
/// </summary>
public sealed partial class SolidWorksAdapter : ICadAdapter
{
    private readonly SolidWorksIcons _art = new();

    public byte[]? Logo() => _art.Logo();

    private const string ProgId = "SldWorks.Application";
    private const int FrontPlaneIndex = 1; // 1 = Front, 2 = Top, 3 = Right in every template language
    private const int TopPlaneIndex = 2;
    private const int RightPlaneIndex = 3;
    private const string LibraryExtension = ".SLDLFP"; // weldment profiles are library feature parts
    private const double PointMatchMetres = 1e-9;
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(3);

    // Documents this adapter built, so only these can be saved or meshed. Keyed by SOLIDWORKS process
    // and title (titles like "Part1" repeat in a new session). Deliberately no COM references are held
    // between calls: an outside reference stops SOLIDWORKS from closing cleanly.
    private readonly HashSet<(int ProcessId, string Title)> _built = [];

    public string Name => "SOLIDWORKS";

    public CadConnectionInfo GetStatus()
    {
        try
        {
            return Session("status", () =>
            {
                var app = Attach(startIfNotRunning: false);
                return app is null ? NotRunning(NotRunningMessage()) : Connected(app);
            });
        }
        catch (CadException ex)
        {
            return NotRunning(ex.Message); // e.g. SOLIDWORKS closing while we asked
        }
    }

    public CadConnectionInfo Connect() => Session("connect", () =>
    {
        var app = Attach(startIfNotRunning: true)
            ?? throw new CadException("connect", "SOLIDWORKS did not start.");
        return Connected(app);
    });

    public CadBuildResult Build(PartRecipe recipe) => Session("build", () => BuildInSession(recipe));

    public CadSaveResult Save(string documentTitle, string path, bool overwrite) =>
        Session("save", () => SaveInSession(documentTitle, path, overwrite));

    public PreviewMesh GetMesh(string documentTitle) => Session("mesh", () => MeshInSession(documentTitle));

    public CadMemberTest TestWeldmentProfile(string path) => Session("test structural member", () => TestProfileInSession(path));

    public bool IsOpen(string path) => Session("check open files",
        () => Attach(startIfNotRunning: false)?.GetOpenDocumentByName(System.IO.Path.GetFullPath(path)) is not null);

    public void Close(string documentTitle) => Session("close", () =>
    {
        // Only documents this adapter built: never one the user opened or made.
        var app = Attach(startIfNotRunning: false);
        if (app is not null && FindBuilt(app, documentTitle) is not null)
        {
            app.CloseDoc(documentTitle);
            _built.Remove((app.GetProcessID(), documentTitle));
        }

        return true;
    });

    private CadConnectionInfo NotRunning(string message) => new(false, Name, null, message);

    /// <summary>
    /// Runs one operation and then drops every COM reference it created. The work must return plain data
    /// only. COM failures (including SOLIDWORKS being closed part way) become <see cref="CadException"/>.
    /// </summary>
    private static T Session<T>(string step, Func<T> work)
    {
        try
        {
            return work();
        }
        catch (COMException ex)
        {
            throw new CadException(step, Explain(ex), ex);
        }
        catch (InvalidComObjectException ex)
        {
            throw new CadException(step, ClosedMessage, ex);
        }
        finally
        {
            ReleaseComReferences();
        }
    }

    private const string ClosedMessage = "SOLIDWORKS was closed or stopped responding.";

    private static string Explain(COMException ex) => unchecked((uint)ex.HResult) switch
    {
        0x80010108 or 0x80010007 or 0x80010012 or 0x800706BA or 0x800706BE => ClosedMessage,
        _ => $"SOLIDWORKS reported an error: {ex.Message}",
    };

    /// <summary>Runtime callable wrappers are only released when collected.</summary>
    private static void ReleaseComReferences()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private CadBuildResult BuildInSession(PartRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        var problems = recipe.Validate();
        if (problems.Count > 0)
        {
            throw new CadException("validate", string.Join(" ", problems));
        }

        var app = Attach(startIfNotRunning: false)
            ?? throw new CadException("connect", "SOLIDWORKS is not running. Connect first.");

        var step = "new part from template";
        var warnings = new List<string>();
        string? partTitle = null;
        try
        {
            var template = FindPartTemplate(app);
            var model = app.NewDocument(template, 0, 0, 0) as ModelDoc2
                ?? throw new CadException(step, $"SOLIDWORKS could not create a part from the template '{template}'.");
            // Ours from the start, so a batch can close it if a later step fails.
            partTitle = recipe.FileStem is { Length: > 0 } stem ? NameDocument(app, model, stem) : model.GetTitle();
            _built.Add((app.GetProcessID(), partTitle));

            var separateBodies = new List<(Feature Feature, SeparateBody Style)>();
            using var quiet = new QuietUpdates(app, model);
            RecipeMateReference? mateReference = null;
            Feature? patternAxis = null;
            foreach (var op in recipe.Operations)
            {
                switch (op)
                {
                    case RevolveProfile revolve:
                        var made = Revolve(app, model, revolve, recipe.Axis, s => step = s);
                        if (revolve.Body is { } style)
                        {
                            separateBodies.Add((made, style));
                        }

                        break;
                    case PatternedRevolve patterned:
                        patternAxis ??= AxisOfPatterns(model, recipe.Axis, "Bearing Axis", s => step = s);
                        foreach (var instance in Pattern(app, model, patterned, patternAxis, recipe.Axis, s => step = s))
                        {
                            if (patterned.Element.Body is { } look)
                            {
                                separateBodies.Add((instance, look));
                            }
                        }

                        break;
                    case ExtrudeProfile extrude:
                        Extrude(app, model, extrude, s => step = s);
                        break;
                    case ToothCut teeth:
                        patternAxis ??= AxisOfPatterns(model, recipe.Axis, "Gear Axis", s => step = s);
                        CutTeeth(app, model, teeth, patternAxis, s => step = s);
                        break;
                    case ExtrudeSketch sketched:
                        Extrude(app, model, sketched.Name, false, 0, sketched.Depth,
                            (sketcher, toSketch) => DrawLoops(model, sketcher, toSketch, sketched.Name, sketched.Loops), s => step = s);
                        break;
                    case ThreadFeature thread:
                        AddThread(model, thread, warnings, s => step = s);
                        break;
                    case ProfileSketch sketch:
                        DrawSketch(app, model, sketch, s => step = s);
                        break;
                    case RecipeMateReference mate:
                        // One per part (the first): an edge mate only fixes the axis and the face, so a
                        // bearing's one serves shaft and housing alike. Made below, once the part is finished.
                        mateReference ??= mate;
                        break;
                    default:
                        throw new CadException(op.Name, $"'{op.GetType().Name}' is not supported by the SOLIDWORKS adapter yet.");
                }
            }

            if (patternAxis is not null)
            {
                step = "hide the pattern axis";
                model.ClearSelection2(true);
                patternAxis.Select2(false, 0);
                model.BlankRefGeom();
                model.ClearSelection2(true);
            }

            step = "custom properties";
            var properties = model.Extension.CustomPropertyManager[""];
            foreach (var (name, value) in recipe.FileProperties)
            {
                var result = properties.Add3(name, (int)swCustomInfoType_e.swCustomInfoText, value,
                    (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
                if (result != (int)swCustomInfoAddResult_e.swCustomInfoAddResult_AddedOrChanged)
                {
                    warnings.Add($"Custom property '{name}' was not written (code {result}).");
                }
            }

            if (recipe.Material is { } material)
            {
                step = "material";
                ApplyMaterial(model, material, warnings);
            }

            // After the part material, so a body's own material and colour are not covered by it.
            foreach (var (feature, style) in separateBodies)
            {
                step = $"{style.Material ?? feature.Name} body";
                StyleBody(model, feature, style, warnings);
            }

            step = "rebuild";
            quiet.Dispose();
            model.ClearSelection2(true);
            model.ForceRebuild3(false);
            if (mateReference is not null)
            {
                step = "mate reference"; // SOLIDWORKS' own command: it needs the screen updates back on
                AddMateReference(app, model, mateReference, recipe.Axis, warnings);
            }

            if (recipe.ExpectedSketch is null)
            {
                model.ShowNamedView2("*Isometric", (int)swStandardViews_e.swIsometricView);
            }
            else
            {
                model.ShowNamedView2("*Front", (int)swStandardViews_e.swFrontView);
            }

            model.ViewZoomtofit2();

            step = "measure";
            var measured = InCommand(app, () => Measure(model));
            var profile = recipe.ExpectedSketch is null ? null : MeasureSketch(model, recipe.Operations.OfType<ProfileSketch>().First().Name);
            if (measured is null && recipe.ExpectedSketch is null)
            {
                warnings.Add("The part has no solid body.");
            }

            var title = model.GetTitle();
            _built.Add((app.GetProcessID(), title));
            return new CadBuildResult(title, measured, warnings, FeatureTree(model)) { Sketch = profile };
        }
        catch (COMException ex)
        {
            throw new CadException(step, Explain(ex), ex) { DocumentTitle = partTitle };
        }
        catch (CadException ex) when (ex.DocumentTitle is null && partTitle is not null)
        {
            throw new CadException(ex.Step, ex.Message, ex) { DocumentTitle = partTitle };
        }
    }

    /// <summary>Work that makes many calls into SOLIDWORKS, done as one command: it doesn't redraw or update
    /// between them, which makes them many times quicker on a part with many faces (a gear: 14 s down to 0.4).</summary>
    private static T InCommand<T>(ISldWorks app, Func<T> work)
    {
        var before = app.CommandInProgress;
        app.CommandInProgress = true;
        try
        {
            return work();
        }
        finally
        {
            app.CommandInProgress = before;
        }
    }

    /// <summary>Titles a new part with its file name, so it isn't just "Part12" and "Save" offers the right
    /// name. SOLIDWORKS can't have two documents of one name, so a repeat gets " (2)".</summary>
    private static string NameDocument(ISldWorks app, ModelDoc2 model, string stem)
    {
        static string Bare(string title) => title.EndsWith(".SLDPRT", StringComparison.OrdinalIgnoreCase)
            || title.EndsWith(LibraryExtension, StringComparison.OrdinalIgnoreCase) ? title[..^7] : title;

        var taken = (app.GetDocuments() as object[] ?? []).OfType<ModelDoc2>()
            .Select(d => Bare(d.GetTitle())).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var name = stem;
        for (var n = 2; taken.Contains(name) && n < 100; n++)
        {
            name = $"{stem} ({n})";
        }

        model.SetTitle2(name); // if SOLIDWORKS refuses, the part keeps its own name
        return model.GetTitle();
    }

    private CadSaveResult SaveInSession(string documentTitle, string path, bool overwrite)
    {
        var app = Attach(startIfNotRunning: false);
        if (app is null)
        {
            return new(CadSaveStatus.Failed, "SOLIDWORKS is not running.");
        }

        if (FindBuilt(app, documentTitle) is not { } model)
        {
            return new(CadSaveStatus.NotFound, $"'{documentTitle}' is no longer open in SOLIDWORKS.");
        }

        var fullPath = System.IO.Path.GetFullPath(path);
        var folder = System.IO.Path.GetDirectoryName(fullPath);
        var fileName = System.IO.Path.GetFileName(fullPath);
        if (folder is null || !Directory.Exists(folder))
        {
            return new(CadSaveStatus.Failed, $"Folder not found: {folder}");
        }

        if (File.Exists(fullPath))
        {
            // PDM vault files are read-only while checked in: never touch them (VBA Dir() missed these).
            if ((File.GetAttributes(fullPath) & FileAttributes.ReadOnly) != 0)
            {
                return new(CadSaveStatus.ReadOnly, $"{fileName} in {folder} is read-only (checked in to a PDM vault?). The part is left open, unsaved.");
            }

            if (app.GetOpenDocumentByName(fullPath) is ModelDoc2 open && !ReferenceEquals(open, model))
            {
                return new(CadSaveStatus.OpenInCad, $"{fileName} is already open in SOLIDWORKS: close it to replace it. The new part is left open, unsaved.");
            }

            if (!overwrite)
            {
                return new(CadSaveStatus.Exists, $"{fileName} already exists in {folder}. Overwrite it?");
            }
        }

        var library = fileName.EndsWith(LibraryExtension, StringComparison.OrdinalIgnoreCase);
        try
        {
            int errors = 0, saveWarnings = 0;
            if (library)
            {
                // The selected sketch becomes the library feature, as when saving a profile by hand.
                model.ClearSelection2(true);
                if ((model as PartDoc)?.FeatureByName(ProfileRecipeSketch) is not Feature profile || !profile.Select2(false, 0))
                {
                    return new(CadSaveStatus.Failed, $"The '{ProfileRecipeSketch}' sketch is missing, so it can't be saved as a profile.");
                }
            }

            var saved = model.Extension.SaveAs(fullPath, (int)swSaveAsVersion_e.swSaveAsCurrentVersion,
                (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, ref errors, ref saveWarnings);
            if (!saved)
            {
                return new(CadSaveStatus.Failed,
                    $"Save failed (SOLIDWORKS error code {errors}). If the folder is in a PDM vault, check the file isn't checked out to someone else.");
            }

            if (library)
            {
                model.ClearSelection2(true);
                if (!File.Exists(fullPath))
                {
                    return new(CadSaveStatus.Failed, $"SOLIDWORKS reported the save but the file isn't there: {fullPath}");
                }
            }
            else
            {
                // Material link property, as the macro does after saving (needs the file name).
                model.Extension.CustomPropertyManager[""].Add3("Material", (int)swCustomInfoType_e.swCustomInfoText,
                    $"\"SW-Material@{fileName}\"", (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
                model.Save3((int)swSaveAsOptions_e.swSaveAsOptions_Silent, ref errors, ref saveWarnings);
            }

            var processId = app.GetProcessID();
            _built.Remove((processId, documentTitle));
            var title = model.GetTitle();
            _built.Add((processId, title));
            return new(CadSaveStatus.Saved, $"Saved {fullPath}", fullPath, title);
        }
        catch (COMException ex)
        {
            return new(CadSaveStatus.Failed, $"Save failed: {ex.Message}");
        }
    }

    private PreviewMesh MeshInSession(string documentTitle)
    {
        var app = Attach(startIfNotRunning: false);
        if (app is null || FindBuilt(app, documentTitle) is not { } model || model is not PartDoc)
        {
            throw new CadException("mesh", $"'{documentTitle}' is no longer open in SOLIDWORKS.");
        }

        var positions = new List<float>();
        foreach (var face in SolidFaces(model))
        {
            if (face.GetTessTriangles(true) is float[] triangles)
            {
                foreach (var v in triangles)
                {
                    positions.Add((float)Units.MetresToMm(v)); // xyz per vertex, 3 vertices per triangle
                }
            }
        }

        return new PreviewMesh([.. positions], [.. Enumerable.Range(0, positions.Count / 3)], Approximate: false);
    }

    /// <summary>The open document this adapter built with that title, or null if it has been closed.</summary>
    private ModelDoc2? FindBuilt(ISldWorks app, string title) =>
        _built.Contains((app.GetProcessID(), title)) && app.GetDocuments() is object[] documents
            ? documents.OfType<ModelDoc2>().FirstOrDefault(d => d.GetTitle() == title)
            : null;

    private static ISldWorks? Attach(bool startIfNotRunning)
    {
        var app = FindOpenInstance();
        if (!startIfNotRunning)
        {
            return app;
        }

        if (app is null)
        {
            var type = Type.GetTypeFromProgID(ProgId)
                ?? throw new CadException("connect", "SOLIDWORKS is not installed (SldWorks.Application is not registered).");
            app = Activator.CreateInstance(type) as ISldWorks;
            if (app is null)
            {
                return null;
            }

            app.Visible = true;
            WaitForStartup(app);
            if (!HasWindow(app.GetProcessID()))
            {
                throw new CadException("connect", HiddenProcessMessage);
            }
        }

        app.Visible = true;
        app.UserControl = true; // keep SOLIDWORKS open when this app exits
        return app;
    }

    /// <summary>
    /// A SOLIDWORKS the user can see. A crashed or half-closed one can stay running without a window and
    /// still answer COM calls, so parts would be built where nobody can see them: never attach to those.
    /// </summary>
    private static ISldWorks? FindOpenInstance()
    {
        foreach (var (id, hasWindow) in SolidWorksProcesses())
        {
            if (hasWindow && ComInterop.GetRunningObject($"SolidWorks_PID_{id}") is ISldWorks app && IsAlive(app))
            {
                return app;
            }
        }

        return ComInterop.GetActiveObject(ProgId) is ISldWorks active && IsAlive(active) && HasWindow(active.GetProcessID())
            ? active
            : null;
    }

    private static bool HasWindow(int processId) => SolidWorksProcesses().Any(p => p.Id == processId && p.HasWindow);

    private static List<(int Id, bool HasWindow)> SolidWorksProcesses()
    {
        var processes = Process.GetProcessesByName("SLDWORKS");
        try
        {
            var shown = ComInterop.ProcessesWithTitledWindows();
            return [.. processes.Select(p => (p.Id, shown.Contains(p.Id)))];
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    private static string NotRunningMessage() =>
        SolidWorksProcesses().Any(p => !p.HasWindow) ? HiddenProcessMessage : "SOLIDWORKS is not running.";

    private const string HiddenProcessMessage =
        "SOLIDWORKS is not open, but a hidden SLDWORKS process is still running (often after a crash). " +
        "If you have closed SOLIDWORKS, end it in Task Manager.";

    /// <summary>
    /// A freshly started SOLIDWORKS answers calls before it has finished loading, and until then it is not
    /// registered for other processes to find (e.g. this app after a restart). Wait, but not for ever.
    /// </summary>
    private static void WaitForStartup(ISldWorks app)
    {
        var deadline = DateTime.UtcNow + StartupTimeout;
        while (!app.StartupProcessCompleted && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(500);
        }
    }

    private static bool IsAlive(ISldWorks app)
    {
        try
        {
            _ = app.RevisionNumber();
            return true;
        }
        catch (COMException)
        {
            return false;
        }
        catch (InvalidComObjectException)
        {
            return false;
        }
    }

    private CadConnectionInfo Connected(ISldWorks app)
    {
        var version = FormatVersion(app.RevisionNumber());
        return new CadConnectionInfo(true, Name, version, $"Connected to SOLIDWORKS {version}");
    }

    /// <summary>"34.2.1" -> "2026 SP2.1" (major version + 1992 = release year).</summary>
    internal static string FormatVersion(string revision)
    {
        var parts = revision.Split('.');
        if (parts.Length >= 1 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var major) && major > 0)
        {
            var sp = parts.Length >= 3 ? $" SP{parts[1]}.{parts[2]}" : parts.Length == 2 ? $" SP{parts[1]}" : "";
            return $"{major + 1992}{sp}";
        }

        return revision;
    }

    private static string FindPartTemplate(ISldWorks app)
    {
        var template = app.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
        if (!string.IsNullOrWhiteSpace(template) && File.Exists(template))
        {
            return template;
        }

        template = app.GetDocumentTemplate((int)swDocumentTypes_e.swDocPART, "", 0, 0, 0);
        if (!string.IsNullOrWhiteSpace(template) && File.Exists(template))
        {
            return template;
        }

        throw new CadException("new part from template",
            "No part template found. Set one in SOLIDWORKS: Tools > Options > Default Templates > Parts.");
    }

    /// <summary>
    /// Sketches the (Z, R) profile on the Right Plane (sketch Y = radius) with a centreline on model Z,
    /// and revolves it 360°. Which way sketch X runs along model Z is read from the sketch transform,
    /// so the solid always lands on +Z as the recipe says.
    /// </summary>
    private static Feature Revolve(ISldWorks app, ModelDoc2 model, RevolveProfile op, PartAxis axis, Action<string> setStep,
        PatternedRevolve? placed = null)
    {
        // A plane holding the part axis: Right Plane for Z (fasteners), Front Plane for Y (bearings).
        var (planeIndex, planeName) = axis == PartAxis.Z ? (RightPlaneIndex, "Right Plane") : (FrontPlaneIndex, "Front Plane");
        setStep($"{op.Name}: sketch on {planeName}");
        var plane = GetBasePlane(model, planeIndex)
            ?? throw new CadException($"{op.Name}: sketch", $"The part template has no {planeName} (reference plane {planeIndex}).");

        model.ClearSelection2(true);
        plane.Select2(false, 0);
        var sketcher = model.SketchManager;
        sketcher.InsertSketch(true);
        sketcher.AddToDB = true; // no snapping / inference
        try
        {
            var map = SketchMapper(app, (Sketch)sketcher.ActiveSketch);
            (double X, double Y) At(double alongMm, double rMm)
            {
                var along = Units.MmToMetres(alongMm);
                var r = Units.MmToMetres(rMm);
                var p = axis == PartAxis.Z ? map(0, r, along) : map(r, along, 0);
                return Math.Abs(p[2]) < 1e-9
                    ? (p[0], p[1])
                    : throw new CadException("sketch orientation",
                        $"The template's {planeName} does not contain the model {axis} axis; this template is not supported.");
            }

            // A ball or roller is drawn about its own axis, which is placed in the same plane as the part's
            (double X, double Y) Of(ProfilePoint p)
            {
                var at = placed?.Meridian(p) ?? p;
                return At(at.Z, at.R);
            }

            var zFar = op.Points.MaxBy(p => Math.Abs(p.Z)).Z;
            if (Math.Abs(zFar) < 1e-3)
            {
                zFar = 1;
            }

            var origin = Of(new(placed is null ? 0 : op.Points.Min(p => p.Z), 0));
            var far = Of(new(placed is null ? zFar : op.Points.Max(p => p.Z), 0));
            _ = sketcher.CreateCenterLine(origin.X, origin.Y, 0, far.X, far.Y, 0)
                ?? throw new CadException($"{op.Name}: sketch", "Could not draw the axis centreline.");

            var segments = new SketchSegment[op.Points.Count];
            for (var i = 0; i < op.Points.Count; i++)
            {
                var from = Of(op.Points[i]);
                var to = Of(op.Points[(i + 1) % op.Points.Count]);
                if (op.Arcs?.FirstOrDefault(a => a.Index == i) is { } arc)
                {
                    var mid = Of(arc.Mid);
                    segments[i] = sketcher.Create3PointArc(from.X, from.Y, 0, to.X, to.Y, 0, mid.X, mid.Y, 0);
                }
                else
                {
                    segments[i] = sketcher.CreateLine(from.X, from.Y, 0, to.X, to.Y, 0);
                }

                if (segments[i] is null)
                {
                    throw new CadException($"{op.Name}: sketch", $"Could not draw profile segment {i}.");
                }
            }

            MergeCoincidentEnds(model, segments);
        }
        finally
        {
            sketcher.AddToDB = false;
        }

        sketcher.InsertSketch(true); // close the sketch
        var sketchFeature = (Feature)model.FeatureByPositionReverse(0);

        setStep($"{op.Name}: revolve");
        model.ClearSelection2(true);
        sketchFeature.Select2(false, 0);
        var feature = model.FeatureManager.FeatureRevolve2(
            SingleDir: true, IsSolid: true, IsThin: false, IsCut: op.IsCut, ReverseDir: false,
            BothDirectionUpToSameEntity: false,
            Dir1Type: (int)swEndConditions_e.swEndCondBlind, Dir2Type: 0, Dir1Angle: 2 * Math.PI, Dir2Angle: 0,
            OffsetReverse1: false, OffsetReverse2: false, OffsetDistance1: 0, OffsetDistance2: 0,
            ThinType: 0, ThinThickness1: 0, ThinThickness2: 0,
            Merge: op.Body is null, UseFeatScope: true, UseAutoSelect: true)
            ?? throw new CadException($"{op.Name}: revolve", "SOLIDWORKS could not revolve the profile.");

        TryRename(feature, op.Name);
        TryRename(sketchFeature, $"{op.Name} Sketch");
        model.ClearSelection2(true);
        return feature;
    }

    /// <summary>A reference axis along the part axis, for patterns to turn about.</summary>
    private static Feature AxisOfPatterns(ModelDoc2 model, PartAxis axis, string name, Action<string> setStep)
    {
        setStep("pattern axis");

        // The part axis is where two base planes cross: Front and Right for Y, Right and Top for Z
        var first = GetBasePlane(model, axis == PartAxis.Y ? FrontPlaneIndex : TopPlaneIndex);
        var second = GetBasePlane(model, RightPlaneIndex);
        if (first is null || second is null)
        {
            throw new CadException("pattern axis", "The part template is missing a base plane.");
        }

        model.ClearSelection2(true);
        first.Select2(false, 0);
        second.Select2(true, 0);
        if (!model.InsertAxis2(true))
        {
            throw new CadException("pattern axis", "SOLIDWORKS could not make the reference axis.");
        }

        var feature = (Feature)model.FeatureByPositionReverse(0);
        TryRename(feature, name);
        model.ClearSelection2(true);
        return feature;
    }

    /// <summary>One ball, roller or cage pocket, then the rest of them round the axis. Returns the features that
    /// made bodies.</summary>
    private static List<Feature> Pattern(
        ISldWorks app, ModelDoc2 model, PatternedRevolve op, Feature axisFeature, PartAxis axis, Action<string> setStep)
    {
        var seed = Revolve(app, model, op.Element, axis, setStep, op);

        setStep($"{op.Name}: pattern");
        model.ClearSelection2(true);
        axisFeature.Select2(false, 1);
        if (op.Element.IsCut)
        {
            seed.Select2(true, 4); // mark 4: a feature to repeat
        }
        else
        {
            if (seed.GetFaces() is not object[] { Length: > 0 } faces || ((Face2)faces[0]).GetBody() is not Body2 body)
            {
                throw new CadException($"{op.Name}: pattern", $"The {op.Element.Name} body was not found.");
            }

            var data = (SelectData)((SelectionMgr)model.SelectionManager).CreateSelectData();
            data.Mark = 256; // a body to repeat
            body.Select2(true, data);
        }

        var pattern = CircularPattern(model, op.Count)
            ?? throw new CadException($"{op.Name}: pattern", "SOLIDWORKS could not make the pattern.");
        TryRename(pattern, op.Name);
        model.ClearSelection2(true);
        return op.Element.IsCut ? [] : [seed, pattern];
    }

    /// <summary>Material and colour for a feature that made its own body. The colour goes on the faces too:
    /// face and feature appearances sit above part and body ones. Never stops the build (port of StyleInsert).</summary>
    private static void StyleBody(ModelDoc2 model, Feature feature, SeparateBody style, List<string> warnings)
    {
        try
        {
            if (feature.GetFaces() is not object[] { Length: > 0 } faces || ((Face2)faces[0]).GetBody() is not Body2 body)
            {
                warnings.Add($"The {feature.Name} body was not found, so it has no colour or material of its own.");
                return;
            }

            var configuration = model.ConfigurationManager.ActiveConfiguration.Name;
            var applied = style.Material;
            if (style.Material is { } material)
            {
                body.SetMaterialProperty(configuration, MaterialLibrary, material);
                applied = body.GetMaterialPropertyName(configuration, out _);
            }

            if (!string.Equals(applied, style.Material, StringComparison.OrdinalIgnoreCase))
            {
                // Seen on SOLIDWORKS 2026 SP2.1: the call reports success but nothing is applied.
                warnings.Add($"SOLIDWORKS didn't apply \"{style.Material}\" to the {feature.Name} body, so it has the part's material "
                    + $"(mass reads slightly high). To fix it: Solid Bodies > {feature.Name} > Material.");
            }

            // red, green, blue, ambient, diffuse, specular, shininess, transparency, emission
            double[] values = [style.Red, style.Green, style.Blue, 1, 1, 0.4, 0.3, 0, 0];
            feature.SetMaterialPropertyValues2(values, (int)swInConfigurationOpts_e.swAllConfiguration, null);
            foreach (var face in faces.Cast<Face2>())
            {
                face.MaterialPropertyValues = values;
            }
        }
        catch (COMException ex)
        {
            warnings.Add($"The {feature.Name} body's material or colour could not be applied: {ex.Message}");
        }
    }

    /// <summary>Template-language independent: the n-th reference plane in the tree (1 = Front, 2 = Top, 3 = Right).</summary>
    private static Feature? GetBasePlane(ModelDoc2 model, int index)
    {
        var count = 0;
        for (var feature = model.FirstFeature() as Feature; feature is not null; feature = feature.GetNextFeature() as Feature)
        {
            if (feature.GetTypeName2() == "RefPlane" && ++count == index)
            {
                return feature;
            }
        }

        return null;
    }

    /// <summary>
    /// A weldment profile: one sketch on the Front Plane holding every loop (construction ones included)
    /// and the pierce points. Model points are mapped through the sketch transform.
    /// </summary>
    private static void DrawSketch(ISldWorks app, ModelDoc2 model, ProfileSketch op, Action<string> setStep)
    {
        setStep($"{op.Name}: sketch on Front Plane");
        var plane = GetBasePlane(model, FrontPlaneIndex)
            ?? throw new CadException($"{op.Name}: sketch", "The part template has no Front Plane (1st reference plane).");

        model.ClearSelection2(true);
        plane.Select2(false, 0);
        var sketcher = model.SketchManager;
        sketcher.InsertSketch(true);
        sketcher.AddToDB = true;
        try
        {
            var toSketch = SketchMapper(app, (Sketch)sketcher.ActiveSketch);
            DrawLoops(model, sketcher, toSketch, op.Name, op.Loops);
            double[] At(PlanePoint p) => toSketch(Units.MmToMetres(p.X), Units.MmToMetres(p.Y), 0);
            foreach (var point in op.Points)
            {
                var p = At(point);
                sketcher.CreatePoint(p[0], p[1], 0);
            }
        }
        finally
        {
            sketcher.AddToDB = false;
        }

        sketcher.InsertSketch(true);
        TryRename((Feature)model.FeatureByPositionReverse(0), op.Name);
        model.ClearSelection2(true);
    }

    /// <summary>Lines, arcs and circles in the active sketch, each loop's ends joined up.</summary>
    private static void DrawLoops(ModelDoc2 model, SketchManager sketcher, Func<double, double, double, double[]> toSketch, string name,
        IReadOnlyList<SketchLoop> loops)
    {
        double[] At(PlanePoint p) => toSketch(Units.MmToMetres(p.X), Units.MmToMetres(p.Y), 0);
        foreach (var loop in loops)
        {
            var segments = new SketchSegment[loop.Curves.Count];
            for (var i = 0; i < loop.Curves.Count; i++)
            {
                SketchSegment? segment;
                switch (loop.Curves[i])
                {
                    case SketchCircleCurve circle:
                        var c = At(circle.Centre);
                        segment = sketcher.CreateCircleByRadius(c[0], c[1], 0, Units.MmToMetres(circle.Radius));
                        break;
                    case SketchArcCurve arc:
                        double[] from = At(arc.From), to = At(arc.To), mid = At(arc.Mid);
                        segment = sketcher.Create3PointArc(from[0], from[1], 0, to[0], to[1], 0, mid[0], mid[1], 0);
                        break;
                    case SketchLineCurve line:
                        double[] a = At(line.From), b = At(line.To);
                        segment = sketcher.CreateLine(a[0], a[1], 0, b[0], b[1], 0);
                        break;
                    default:
                        throw new CadException($"{name}: sketch", "Unknown sketch curve.");
                }

                segments[i] = segment ?? throw new CadException($"{name}: sketch", "Could not draw part of the profile.");
                if (loop.Construction)
                {
                    segments[i].ConstructionGeometry = true;
                }
            }

            MergeCoincidentEnds(model, segments);
        }
    }

    private static MeasuredSketch? MeasureSketch(ModelDoc2 model, string name)
    {
        if ((model as PartDoc)?.FeatureByName(name) is not Feature feature || feature.GetSpecificFeature2() is not Sketch sketch
            || sketch.GetSketchSegments() is not object[] segments)
        {
            return null;
        }

        double outline = 0, construction = 0;
        foreach (var segment in segments.Cast<SketchSegment>())
        {
            var length = Units.MetresToMm(segment.GetLength());
            if (segment.ConstructionGeometry)
            {
                construction += length;
            }
            else
            {
                outline += length;
            }
        }

        return new MeasuredSketch(segments.Length, outline, construction);
    }

    /// <summary>Inserts the saved profile on a 100 mm line in a scratch part (port of TestProfile).</summary>
    private static CadMemberTest TestProfileInSession(string path)
    {
        var app = Attach(startIfNotRunning: false)
            ?? throw new CadException("connect", "SOLIDWORKS is not running. Connect first.");
        var model = app.NewDocument(FindPartTemplate(app), 0, 0, 0) as ModelDoc2
            ?? throw new CadException("test structural member", "SOLIDWORKS could not create a scratch part.");
        try
        {
            var plane = GetBasePlane(model, TopPlaneIndex)
                ?? throw new CadException("test structural member", "The part template has no Top Plane (2nd reference plane).");
            model.ClearSelection2(true);
            plane.Select2(false, 0);
            var sketcher = model.SketchManager;
            sketcher.InsertSketch(true);
            sketcher.AddToDB = true;
            var line = sketcher.CreateLine(0, 0, 0, Units.MmToMetres(CadMemberTest.LengthMm), 0, 0);
            sketcher.AddToDB = false;
            sketcher.InsertSketch(true);
            if (line is null)
            {
                throw new CadException("test structural member", "Could not draw the path line.");
            }

            model.ClearSelection2(true);
            model.FeatureManager.InsertWeldmentFeature();
            var group = (StructuralMemberGroup)model.FeatureManager.CreateStructuralMemberGroup();
            group.Segments = new DispatchWrapper[] { new(line) };
            var groups = new DispatchWrapper[] { new(group) };
            var member = model.FeatureManager.InsertStructuralWeldment5(path, 1, false, groups, "")
                ?? model.FeatureManager.InsertStructuralWeldment4(path, 1, false, groups);
            if (member is null)
            {
                return new CadMemberTest(null, "SOLIDWORKS wouldn't insert it as a structural member");
            }

            return Measure(model) is { } measured
                ? new CadMemberTest(measured.VolumeMm3, null)
                : new CadMemberTest(null, "the structural member made no solid body");
        }
        finally
        {
            app.CloseDoc(model.GetTitle());
        }
    }

    /// <summary>Joins segment ends that sit on the same point so the profile is one closed loop.</summary>
    private static void MergeCoincidentEnds(ModelDoc2 model, SketchSegment[] segments)
    {
        var ends = new List<(int Segment, SketchPoint Point)>();
        for (var i = 0; i < segments.Length; i++)
        {
            if (segments[i] is SketchLine line)
            {
                ends.Add((i, (SketchPoint)line.GetStartPoint2()));
                ends.Add((i, (SketchPoint)line.GetEndPoint2()));
            }
            else if (segments[i] is SketchArc arc)
            {
                ends.Add((i, (SketchPoint)arc.GetStartPoint2()));
                ends.Add((i, (SketchPoint)arc.GetEndPoint2()));
            }
        }

        // Read each position once: a COM call per comparison is slow on many-cornered profiles.
        var at = ends.Select(e => (e.Point.X, e.Point.Y)).ToArray();
        for (var a = 0; a < ends.Count; a++)
        {
            for (var b = a + 1; b < ends.Count; b++)
            {
                if (ends[a].Segment != ends[b].Segment && Math.Abs(at[a].X - at[b].X) < PointMatchMetres
                    && Math.Abs(at[a].Y - at[b].Y) < PointMatchMetres)
                {
                    model.ClearSelection2(true);
                    ends[a].Point.Select4(false, null);
                    ends[b].Point.Select4(true, null);
                    model.SketchAddConstraints("sgMERGEPOINTS");
                }
            }
        }

        model.ClearSelection2(true);
    }

    /// <summary>
    /// Polygon sketched on the Front Plane (model XY, z = 0) and extruded blind along Z, from the plane or
    /// (cuts only) from an offset to ZStart. Points are mapped through the sketch transform, and the directions
    /// are set from the sketch normal, so the result does not depend on how the template's Front Plane is
    /// oriented. SOLIDWORKS extrudes a boss along the sketch normal by default but a cut against it, while
    /// the start offset of a cut is measured along the normal.
    /// </summary>
    private static Feature Extrude(ISldWorks app, ModelDoc2 model, ExtrudeProfile op, Action<string> setStep) =>
        Extrude(app, model, op.Name, op.IsCut, op.ZStart, op.ZEnd, (sketcher, toSketch) =>
        {
            var segments = new SketchSegment[op.Points.Count];
            for (var i = 0; i < op.Points.Count; i++)
            {
                var p = op.Points[i];
                var q = op.Points[(i + 1) % op.Points.Count];
                var a = toSketch(Units.MmToMetres(p.X), Units.MmToMetres(p.Y), 0);
                var b = toSketch(Units.MmToMetres(q.X), Units.MmToMetres(q.Y), 0);
                segments[i] = sketcher.CreateLine(a[0], a[1], 0, b[0], b[1], 0)
                    ?? throw new CadException($"{op.Name}: sketch", $"Could not draw profile segment {i}.");
            }

            MergeCoincidentEnds(model, segments);
            if (op.HoleRadiusMm > 0)
            {
                var centre = toSketch(0, 0, 0);
                _ = sketcher.CreateCircleByRadius(centre[0], centre[1], 0, Units.MmToMetres(op.HoleRadiusMm))
                    ?? throw new CadException($"{op.Name}: sketch", "Could not draw the bore circle.");
            }
        }, setStep);

    /// <summary>The sketch drawn by <paramref name="draw"/> (given model points mapped to sketch points), then
    /// the boss or cut.</summary>
    private static Feature Extrude(ISldWorks app, ModelDoc2 model, string name, bool isCut, double zStart, double zEnd,
        Action<SketchManager, Func<double, double, double, double[]>> draw, Action<string> setStep)
    {
        var op = new { Name = name, IsCut = isCut, ZStart = zStart, ZEnd = zEnd };
        if (!op.IsCut && Math.Abs(op.ZStart) > 1e-9)
        {
            throw new CadException(op.Name, "Boss extrusions must start on the Front Plane (z = 0) in this version.");
        }

        setStep($"{op.Name}: sketch on Front Plane");
        var plane = GetBasePlane(model, FrontPlaneIndex)
            ?? throw new CadException($"{op.Name}: sketch", "The part template has no Front Plane (1st reference plane).");

        model.ClearSelection2(true);
        plane.Select2(false, 0);
        var sketcher = model.SketchManager;
        sketcher.InsertSketch(true);
        sketcher.AddToDB = true;
        bool reverse;
        int normalZ;
        try
        {
            var toSketch = SketchMapper(app, (Sketch)sketcher.ActiveSketch);
            var normal = Sub(toSketch(0, 0, 1), toSketch(0, 0, 0)); // model +Z in sketch coordinates
            if (Math.Abs(Math.Abs(normal[2]) - 1) > 1e-6)
            {
                throw new CadException("sketch orientation", "The template's Front Plane is not square to model Z; this template is not supported.");
            }

            normalZ = Math.Sign(normal[2]);
            reverse = normalZ != Math.Sign(op.ZEnd - op.ZStart);
            draw(sketcher, toSketch);
        }
        finally
        {
            sketcher.AddToDB = false;
        }

        sketcher.InsertSketch(true);
        var sketchFeature = (Feature)model.FeatureByPositionReverse(0);

        setStep($"{op.Name}: {(op.IsCut ? "cut" : "extrude")}");
        model.ClearSelection2(true);
        sketchFeature.Select2(false, 0);
        var depth = Units.MmToMetres(Math.Abs(op.ZEnd - op.ZStart));
        var blind = (int)swEndConditions_e.swEndCondBlind;
        var offset = Units.MmToMetres(Math.Abs(op.ZStart));
        var from = (int)(offset > 0 ? swStartConditions_e.swStartOffset : swStartConditions_e.swStartSketchPlane);
        var flipOffset = offset > 0 && Math.Sign(op.ZStart) != normalZ;
        var feature = op.IsCut
            ? model.FeatureManager.FeatureCut4(
                Sd: true, Flip: false, Dir: !reverse, T1: blind, T2: blind, D1: depth, D2: 0,
                Dchk1: false, Dchk2: false, Ddir1: false, Ddir2: false, Dang1: 0, Dang2: 0,
                OffsetReverse1: false, OffsetReverse2: false, TranslateSurface1: false, TranslateSurface2: false,
                NormalCut: false, UseFeatScope: true, UseAutoSelect: true, AssemblyFeatureScope: true,
                AutoSelectComponents: true, PropagateFeatureToParts: false, T0: from, StartOffset: offset,
                FlipStartOffset: flipOffset, OptimizeGeometry: false)
            : model.FeatureManager.FeatureExtrusion2(
                Sd: true, Flip: false, Dir: reverse, T1: blind, T2: blind, D1: depth, D2: 0,
                Dchk1: false, Dchk2: false, Ddir1: false, Ddir2: false, Dang1: 0, Dang2: 0,
                OffsetReverse1: false, OffsetReverse2: false, TranslateSurface1: false, TranslateSurface2: false,
                Merge: true, UseFeatScope: true, UseAutoSelect: true, T0: from, StartOffset: offset, FlipStartOffset: flipOffset);
        if (feature is null)
        {
            throw new CadException($"{op.Name}: extrude", "SOLIDWORKS could not extrude the profile.");
        }

        TryRename(feature, op.Name);
        TryRename(sketchFeature, $"{op.Name} Sketch");
        model.ClearSelection2(true);
        return feature;
    }

    /// <summary>One tooth space cut through the blank, then repeated round the axis (a worm of one start has the
    /// one).</summary>
    private static void CutTeeth(ISldWorks app, ModelDoc2 model, ToothCut op, Feature axisFeature, Action<string> setStep)
    {
        var first = op.Count > 1 ? $"{op.Name} Space" : op.Name;
        var seed = op.TwistDegrees == 0
            ? Extrude(app, model, first, true, 0, op.Depth,
                (sketcher, toSketch) => DrawLoops(model, sketcher, toSketch, op.Name, [op.Space]), setStep)
            : TwistedCut(app, model, op, first, setStep);
        if (op.Count == 1)
        {
            return;
        }

        setStep($"{op.Name}: pattern");
        model.ClearSelection2(true);
        axisFeature.Select2(false, 1);
        seed.Select2(true, 4); // mark 4: a feature to repeat
        // A geometry pattern copies the faces instead of solving each tooth again: the teeth are all alike
        var pattern = CircularPattern(model, op.Count, geometry: true)
            ?? throw new CadException($"{op.Name}: pattern", "SOLIDWORKS could not make the pattern.");
        TryRename(pattern, op.Name);
        model.ClearSelection2(true);
    }

    /// <summary>The tooth space swept along the axis, turning as it goes: a helical gear, a worm wheel or the
    /// thread of a worm. The path is a line on the Right Plane, along model Z.</summary>
    private static Feature TwistedCut(ISldWorks app, ModelDoc2 model, ToothCut op, string name, Action<string> setStep)
    {
        var sketcher = model.SketchManager;
        Feature SketchOn(int planeIndex, string what, Action<Func<double, double, double, double[]>> draw)
        {
            setStep($"{name}: {what} sketch");
            var plane = GetBasePlane(model, planeIndex)
                ?? throw new CadException($"{name}: sketch", "The part template is missing a base plane.");
            model.ClearSelection2(true);
            plane.Select2(false, 0);
            sketcher.InsertSketch(true);
            sketcher.AddToDB = true;
            try
            {
                draw(SketchMapper(app, (Sketch)sketcher.ActiveSketch));
            }
            finally
            {
                sketcher.AddToDB = false;
            }

            sketcher.InsertSketch(true);
            var feature = (Feature)model.FeatureByPositionReverse(0);
            TryRename(feature, $"{name} {what}");
            return feature;
        }

        var profile = SketchOn(FrontPlaneIndex, "Sketch", toSketch => DrawLoops(model, sketcher, toSketch, name, [op.Space]));
        var path = SketchOn(RightPlaneIndex, "Path", toSketch =>
        {
            var (from, to) = (toSketch(0, 0, 0), toSketch(0, 0, Units.MmToMetres(op.Depth)));
            _ = sketcher.CreateLine(from[0], from[1], 0, to[0], to[1], 0)
                ?? throw new CadException($"{name}: path", "Could not draw the path line.");
        });

        setStep($"{name}: swept cut");
        model.ClearSelection2(true);
        profile.Select2(false, 1);
        path.Select2(true, 4);
        var sweep = model.FeatureManager.InsertCutSwept5(
            Propagate: false, Alignment: false, TwistCtrlOption: (short)swTwistControlType_e.swTwistControlConstantTwistAlongPath,
            KeepTangency: false, BAdvancedSmoothing: false, StartMatchingType: 0, EndMatchingType: 0, IsThinBody: false,
            Thickness1: 0, Thickness2: 0, ThinType: 0, PathAlign: 0, UseFeatScope: true, UseAutoSelect: true,
            TwistAngle: Math.Abs(op.TwistDegrees) * Math.PI / 180, BMergeSmoothFaces: true, AssemblyFeatureScope: false,
            AutoSelectComponents: false, PropagateFeatureToParts: false, CircularProfile: false, CircularProfileDiameter: 0,
            Direction: 0)
            ?? throw new CadException($"{name}: swept cut", "SOLIDWORKS could not sweep the tooth space.");

        // The call ignores the sign of the twist (it always winds right-handed): a left hand is set afterwards
        if (op.TwistDegrees < 0)
        {
            setStep($"{name}: reverse the twist");
            var data = (SweepFeatureData)sweep.GetDefinition();
            if (!data.AccessSelections(model, null))
            {
                throw new CadException($"{name}: swept cut", "SOLIDWORKS would not open the sweep to make it left-handed.");
            }

            data.D1ReverseTwistDir = true;
            if (!sweep.ModifyDefinition(data, model, null))
            {
                data.ReleaseSelectionAccess();
                throw new CadException($"{name}: swept cut", "SOLIDWORKS could not make the sweep left-handed.");
            }
        }

        TryRename(sweep, name);
        model.ClearSelection2(true);
        return sweep;
    }

    private static Feature? CircularPattern(ModelDoc2 model, int count, bool geometry = false) => model.FeatureManager.FeatureCircularPattern5(
        Number: count, Spacing: 2 * Math.PI, FlipDirection: false, DName: "NULL", GeometryPattern: geometry,
        EqualSpacing: true, VaryInstance: false, SyncSubAssemblies: false, BDir2: false, BSymmetric: false,
        Number2: 1, Spacing2: 0, DName2: "NULL", EqualSpacing2: false);

    private static void AddThread(ModelDoc2 model, ThreadFeature op, List<string> warnings, Action<string> setStep)
    {
        var r = op.DiameterMm / 2;
        setStep($"{op.Name}: find thread start edge");
        var startEdge = FindCircularEdge(model, r, op.StartZ)
            ?? throw new CadException($"{op.Name}: find thread start edge", $"No circular edge of diameter {op.DiameterMm} mm at z = {op.StartZ} mm.");

        if (op.Kind == ThreadKind.Cosmetic)
        {
            setStep($"{op.Name}: cosmetic thread");
            model.ClearSelection2(true);
            ((Entity)startEdge).Select4(false, null);
            var cosmetic = model.FeatureManager.InsertCosmeticThread3(
                -1, "", "", Units.MmToMetres(op.CosmeticDiameterMm), CosmeticEndBlind,
                Units.MmToMetres(op.LengthMm), op.Callout)
                ?? throw new CadException($"{op.Name}: cosmetic thread", "SOLIDWORKS could not add the cosmetic thread.");
            TryRename(cosmetic, op.Name);
            model.ClearSelection2(true);
            return;
        }

        setStep($"{op.Name}: thread feature setup");
        var boundingFace = FindPlaneFaceAt(model, op.BoundingFaceZ)
            ?? throw new CadException($"{op.Name}: thread feature setup", $"No flat face at z = {op.BoundingFaceZ} mm to end the thread on.");
        var data = model.FeatureManager.CreateDefinition((int)swFeatureNameID_e.swFmSweepThread) as ThreadFeatureData
            ?? throw new CadException($"{op.Name}: thread feature setup", "The Thread feature is not available in this SOLIDWORKS.");
        data.InitializeThreadData();
        data.ThreadMethod = (int)swThreadMethod_e.swThreadMethod_Cut;
        data.Edge = (Edge)startEdge;
        data.EndCondition = (int)swThreadEndCondition_e.swThreadEndCondition_UpToSelection;
        data.SetEndConditionReference(boundingFace);
        try
        {
            data.Type = op.External ? "Metric Die" : "Metric Tap";
            data.Size = $"{op.SizeLabel}x{op.PitchMm.ToString("0.0#", CultureInfo.InvariantCulture)}";
        }
        catch (COMException)
        {
            // Profile names differ between installs; diameter and pitch are overridden below anyway.
        }

        data.RightHanded = !op.LeftHanded;
        data.DiameterOverride = true;
        data.Diameter = Units.MmToMetres(op.DiameterMm);
        data.PitchOverride = true;
        data.Pitch = Units.MmToMetres(op.PitchMm);
        var stopShort = Math.Abs(op.BoundingFaceZ - op.EndZ);
        if (stopShort > 1e-3)
        {
            data.EndConditionOffset = true;
            data.EndConditionOffsetDistance = Units.MmToMetres(stopShort);
            data.EndConditionOffsetReverse = true; // back from the face toward the start
        }
        else if (op.OverrunMm > 0)
        {
            data.EndConditionOffset = true;
            data.EndConditionOffsetDistance = Units.MmToMetres(op.OverrunMm);
            data.EndConditionOffsetReverse = false; // carry on past the face
        }

        setStep($"{op.Name}: thread feature create");
        var feature = model.FeatureManager.CreateFeature(data) as Feature
            ?? throw new CadException($"{op.Name}: thread feature create",
                "The Thread feature failed. Check SOLIDWORKS Tools > Options > File Locations > Thread Profiles points to a folder of .sldlfp thread profiles.");
        TryRename(feature, op.Name);
        model.ClearSelection2(true);

        if (op.RunoutDepthMm > 0)
        {
            setStep($"{op.Name}: thread runout");
            if (!TryThreadRunout(model, op))
            {
                warnings.Add("The thread runout could not be made; the thread ends square.");
            }
        }
    }

    /// <summary>
    /// The Thread feature stops dead at a flat face lying along the axis. Sketch on that face, convert its
    /// edges and cut blind along its normal (the helix tangent) just far enough to leave the shank, so the
    /// thread fades out like a rolled runout. Never stops the build (port of the macro's ThreadRunout).
    /// </summary>
    private static bool TryThreadRunout(ModelDoc2 model, ThreadFeature op)
    {
        Feature? sketchFeature = null;
        try
        {
            var face = ThreadEndFace(model, op);
            if (face is null)
            {
                return false;
            }

            model.ClearSelection2(true);
            ((Entity)face).Select4(false, null);
            model.SketchManager.InsertSketch(true);
            model.ClearSelection2(true);
            ((Entity)face).Select4(false, null);
            model.SketchManager.SketchUseEdge3(false, false);
            model.SketchManager.InsertSketch(true);
            sketchFeature = (Feature)model.FeatureByPositionReverse(0);
            model.ClearSelection2(true);
            sketchFeature.Select2(false, 0);
            var blind = (int)swEndConditions_e.swEndCondBlind;
            var cut = model.FeatureManager.FeatureCut4(
                Sd: true, Flip: false, Dir: false, T1: blind, T2: 0, D1: Units.MmToMetres(op.RunoutDepthMm), D2: 0,
                Dchk1: false, Dchk2: false, Ddir1: false, Ddir2: false, Dang1: 0, Dang2: 0,
                OffsetReverse1: false, OffsetReverse2: false, TranslateSurface1: false, TranslateSurface2: false,
                NormalCut: false, UseFeatScope: true, UseAutoSelect: true, AssemblyFeatureScope: true,
                AutoSelectComponents: true, PropagateFeatureToParts: false, T0: 0, StartOffset: 0,
                FlipStartOffset: false, OptimizeGeometry: false);
            if (cut is null)
            {
                DeleteFeature(model, sketchFeature);
                return false;
            }

            TryRename(cut, "Thread Runout");
            TryRename(sketchFeature, "Thread Runout Sketch");
            model.ClearSelection2(true);
            return true;
        }
        catch (COMException)
        {
            if (model.SketchManager.ActiveSketch is not null)
            {
                model.SketchManager.InsertSketch(true);
            }

            if (sketchFeature is not null)
            {
                DeleteFeature(model, sketchFeature);
            }

            model.ClearSelection2(true);
            return false;
        }
    }

    /// <summary>The flat face where the modelled thread ends: a plane along the axis, inside the thread
    /// diameter, nearest the bounding face.</summary>
    private static Face2? ThreadEndFace(ModelDoc2 model, ThreadFeature op)
    {
        var limit = Units.MmToMetres((op.DiameterMm / 2) + 0.01);
        var target = Units.MmToMetres(op.BoundingFaceZ);
        Face2? best = null;
        var bestDistance = double.MaxValue;
        foreach (var face in SolidFaces(model))
        {
            if (face.GetSurface() is not Surface { } surface || !surface.IsPlane())
            {
                continue;
            }

            var plane = (double[])surface.PlaneParams; // normal xyz, point xyz
            if (Math.Abs(plane[2]) >= 0.5)
            {
                continue; // square to the axis: an end face, not the thread end
            }

            var box = (double[])face.GetBox();
            if (Math.Abs(box[0]) <= limit && Math.Abs(box[1]) <= limit && Math.Abs(box[3]) <= limit && Math.Abs(box[4]) <= limit)
            {
                var distance = Math.Abs(((box[2] + box[5]) / 2) - target);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = face;
                }
            }
        }

        return best;
    }

    /// <summary>
    /// A mate reference that works on plain geometry: "Default", holding only the circular edge where the
    /// part seats, so dropping it on a hole edge gives concentric and coincident (the owner's working parts
    /// are made this way). A part with no such edge (a pin) gets its cylinder, and the seating face if it
    /// has one.
    /// <para>Made with SOLIDWORKS' own Mate Reference command (select, run, OK), not InsertMateReference2:
    /// the API's references have "Create mates only when names match" ticked, with no argument or property to
    /// clear it, and then nothing mates to a plate. The command's are unticked.</para>
    /// </summary>
    private static void AddMateReference(ISldWorks app, ModelDoc2 model, RecipeMateReference op, PartAxis axis, List<string> warnings)
    {
        try
        {
            var (edge, entities) = InCommand(app, () =>
            {
                var seating = op.SeatingFaceZ is { } seat ? FindSeatingEdge(model, seat, op.CylinderRadiusMm, axis) : null;
                var cylinder = seating is null ? FindCylindricalFace(model, op.CylinderRadiusMm) : null;
                var plane = seating is null && op.SeatingFaceZ is { } z ? FindPlaneFaceAt(model, z, axis) : null;
                return (seating, new[] { (Entity?)seating, (Entity?)cylinder, (Entity?)plane }.OfType<Entity>().ToList());
            });
            if (entities.Count == 0)
            {
                warnings.Add("Mate reference skipped: the part has no seating edge or cylindrical face to use.");
                return;
            }

            // The command works on whatever is in front, which may no longer be this part.
            var errors = 0;
            app.ActivateDoc3(model.GetTitle(), false, (int)swRebuildOnActivation_e.swDontRebuildActiveDoc, ref errors);
            if (app.ActiveDoc is not ModelDoc2 active || active.GetTitle() != model.GetTitle())
            {
                warnings.Add("Mate reference skipped: the new part could not be brought to the front.");
                return;
            }

            model.ClearSelection2(true);
            for (var i = 0; i < entities.Count; i++)
            {
                entities[i].Select4(i > 0, null); // in the order picked: primary, secondary
            }

            app.RunCommand((int)swCommands_e.swCommands_MateReference, "");
            app.RunCommand((int)swCommands_e.swCommands_PmOK, "");

            if (CountMateReferenceEntities(model) != entities.Count)
            {
                warnings.Add("Mate reference could not be created.");
            }
            else if (op.SeatingFaceZ is not null && edge is null)
            {
                warnings.Add($"Mate reference: no circular edge found {op.SeatingFaceZ} mm along the axis, so dropping the part on a hole won't seat it.");
            }
        }
        catch (COMException ex)
        {
            warnings.Add($"Mate reference failed: {ex.Message}");
        }
        finally
        {
            model.ClearSelection2(true);
        }
    }

    /// <summary>Entities held by the part's mate references: 0 when there is none.</summary>
    private static int CountMateReferenceEntities(ModelDoc2 model)
    {
        var count = 0;
        for (var feature = model.FirstFeature() as Feature; feature is not null; feature = feature.GetNextFeature() as Feature)
        {
            if (feature.GetSpecificFeature2() is IMateReference reference)
            {
                count += reference.ReferenceEntityCount;
            }
        }

        return count;
    }

    private const string ProfileRecipeSketch = Core.Profiles.ProfileRecipe.SketchName;
    private const string MaterialLibrary = "SOLIDWORKS Materials";

    // Names in SOLIDWORKS 2026's "SOLIDWORKS Materials" library
    private static readonly CadMaterial[] UsefulMaterials =
    [
        .. new[]
        {
            "Plain Carbon Steel", "AISI 1020", "AISI 1045 Steel, cold drawn", "Alloy Steel", "AISI 4340 Steel, normalized",
            "AISI 304", "AISI 316 Stainless Steel Sheet (SS)", "6061 Alloy", "7075-T6 (SN)", "Brass", "Tin Bearing Bronze",
            "Gray Cast Iron", "Ductile Iron", "Nylon 6/10", "POM Acetal Copolymer",
        }.Select(name => new CadMaterial(name, name)),
    ];

    public IReadOnlyList<CadMaterial> Materials() => UsefulMaterials;
    private const int CosmeticEndBlind = 0; // InsertCosmeticThread3 end type: 0 = blind (as in the macro)

    private static void ApplyMaterial(ModelDoc2 model, string material, List<string> warnings)
    {
        if (model is not PartDoc part)
        {
            return;
        }

        try
        {
            part.SetMaterialPropertyName2("", MaterialLibrary, material);
            var applied = part.GetMaterialPropertyName2("", out _);
            if (!string.Equals(applied, material, StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add($"Material \"{material}\" wasn't found in the SOLIDWORKS Materials library, so no material was applied. Check the exact name (Edit Material).");
            }
        }
        catch (COMException ex)
        {
            warnings.Add($"Material \"{material}\" could not be applied: {ex.Message}");
        }
    }

    // ------------------------------------------------------------ topology (never select by coordinates)

    private static IEnumerable<Face2> SolidFaces(ModelDoc2 model)
    {
        if (model is not PartDoc part || part.GetBodies2((int)swBodyType_e.swSolidBody, false) is not object[] bodies)
        {
            yield break;
        }

        foreach (var body in bodies.Cast<Body2>())
        {
            if (body.GetFaces() is object[] faces)
            {
                foreach (var face in faces.Cast<Face2>())
                {
                    yield return face;
                }
            }
        }
    }

    /// <summary>Circular edge of radius rMm about the Z axis whose centre is nearest zMm.</summary>
    private static Edge? FindCircularEdge(ModelDoc2 model, double rMm, double zMm)
    {
        var r = Units.MmToMetres(rMm);
        var z = Units.MmToMetres(zMm);
        Edge? best = null;
        var bestDistance = double.MaxValue;
        var seen = new HashSet<Edge>(ReferenceEqualityComparer.Instance);
        foreach (var face in SolidFaces(model))
        {
            if (face.GetEdges() is not object[] edges)
            {
                continue;
            }

            foreach (var edge in edges.Cast<Edge>())
            {
                if (!seen.Add(edge) || edge.GetCurve() is not Curve { } curve || !curve.IsCircle())
                {
                    continue;
                }

                var c = (double[])curve.CircleParams; // centre xyz, axis xyz, radius
                if (Math.Abs(c[6] - r) < 1e-7 && Math.Abs(c[0]) < 1e-7 && Math.Abs(c[1]) < 1e-7)
                {
                    var distance = Math.Abs(c[2] - z);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = edge;
                    }
                }
            }
        }

        return best;
    }

    /// <summary>The circular edge about the part axis, this far along it (mm), nearest the radius given: the
    /// shank under a head, the countersink of a nut, the bore of a washer.</summary>
    private static Edge? FindSeatingEdge(ModelDoc2 model, double zMm, double nearRadiusMm, PartAxis axis)
    {
        var (along, across) = axis == PartAxis.Y ? (1, 2) : (2, 1); // CircleParams: centre xyz, axis xyz, radius
        var z = Units.MmToMetres(zMm);
        var r = Units.MmToMetres(nearRadiusMm);
        Edge? best = null;
        var bestDistance = double.MaxValue;
        foreach (var face in SolidFaces(model))
        {
            if (face.GetEdges() is not object[] edges)
            {
                continue;
            }

            foreach (var edge in edges.Cast<Edge>())
            {
                if (edge.GetCurve() is not Curve { } curve || !curve.IsCircle())
                {
                    continue;
                }

                var c = (double[])curve.CircleParams;
                if (Math.Abs(c[0]) < 1e-7 && Math.Abs(c[across]) < 1e-7 && Math.Abs(c[along] - z) < 1e-7
                    && Math.Abs(Math.Abs(c[3 + along]) - 1) < 1e-6 && Math.Abs(c[6] - r) < bestDistance)
                {
                    bestDistance = Math.Abs(c[6] - r);
                    best = edge;
                }
            }
        }

        return best;
    }

    /// <summary>Largest flat face square to the part axis, this far along it (mm).</summary>
    private static Face2? FindPlaneFaceAt(ModelDoc2 model, double zMm, PartAxis axis = PartAxis.Z)
    {
        var along = axis == PartAxis.Y ? 1 : 2; // PlaneParams: normal x, y, z, then a point x, y, z
        var z = Units.MmToMetres(zMm);
        return SolidFaces(model)
            .Where(f => f.GetSurface() is Surface { } s && s.IsPlane()
                && ((double[])s.PlaneParams) is var p && Math.Abs(Math.Abs(p[along]) - 1) < 1e-6 && Math.Abs(p[3 + along] - z) < 1e-7)
            .MaxBy(f => f.GetArea());
    }

    /// <summary>Largest cylindrical face of radius rMm.</summary>
    private static Face2? FindCylindricalFace(ModelDoc2 model, double rMm)
    {
        var r = Units.MmToMetres(rMm);
        return SolidFaces(model)
            .Where(f => f.GetSurface() is Surface { } s && s.IsCylinder() && Math.Abs(((double[])s.CylinderParams)[6] - r) < 1e-6)
            .MaxBy(f => f.GetArea());
    }

    private static void DeleteFeature(ModelDoc2 model, Feature feature)
    {
        model.ClearSelection2(true);
        feature.Select2(false, 0);
        if (!model.Extension.DeleteSelection2((int)swDeleteSelectionOptions_e.swDelete_Absorbed))
        {
            model.EditDelete();
        }

        model.ClearSelection2(true);
    }

    /// <summary>Maps model points (metres) into the active sketch's coordinates.</summary>
    private static Func<double, double, double, double[]> SketchMapper(ISldWorks app, Sketch sketch)
    {
        var math = (MathUtility)app.GetMathUtility();
        var transform = sketch.ModelToSketchTransform;
        return (x, y, z) =>
            (double[])((MathPoint)((MathPoint)math.CreatePoint(new[] { x, y, z })).MultiplyTransform(transform)).ArrayData;
    }

    private static double[] Sub(double[] a, double[] b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];

    private static void TryRename(Feature feature, string name)
    {
        try
        {
            feature.Name = name;
        }
        catch (COMException)
        {
            // A clashing name is cosmetic; keep SOLIDWORKS' default.
        }
    }

    /// <summary>Features after the origin and base planes, as "Name (type)".</summary>
    private static List<string> FeatureTree(ModelDoc2 model)
    {
        var list = new List<string>();
        var started = false;
        for (var feature = model.FirstFeature() as Feature; feature is not null; feature = feature.GetNextFeature() as Feature)
        {
            var type = feature.GetTypeName2();
            started |= type == "OriginProfileFeature";
            if (started && type != "OriginProfileFeature")
            {
                list.Add($"{feature.Name} ({type})");

                // Cosmetic threads hang under the feature that owns their edge.
                for (var sub = feature.GetFirstSubFeature() as Feature; sub is not null; sub = sub.GetNextSubFeature() as Feature)
                {
                    if (sub.GetTypeName2() == "CosmeticThread")
                    {
                        list.Add($"{sub.Name} (CosmeticThread)");
                    }
                }
            }
        }

        return list;
    }

    /// <summary>Volume and exact extents of all solid bodies, in mm.</summary>
    /// <summary>
    /// Stops SOLIDWORKS redrawing the screen and the feature tree after every step of a build, and puts
    /// both back afterwards (also when the build fails).
    /// </summary>
    private sealed class QuietUpdates : IDisposable
    {
        private readonly ISldWorks _app;
        private readonly ModelDoc2 _model;
        private bool _restored;

        public QuietUpdates(ISldWorks app, ModelDoc2 model)
        {
            _app = app;
            _model = model;
            Set(quiet: true);
        }

        public void Dispose()
        {
            if (!_restored)
            {
                _restored = true;
                Set(quiet: false);
                _model.FeatureManager.UpdateFeatureTree();
            }
        }

        private void Set(bool quiet)
        {
            try
            {
                _app.CommandInProgress = quiet;
                _model.FeatureManager.EnableFeatureTree = !quiet;
                if (_model.ActiveView is ModelView view)
                {
                    view.EnableGraphicsUpdate = !quiet;
                }
            }
            catch (COMException)
            {
                // SOLIDWORKS has gone: the build reports that itself.
            }
        }
    }

    private static MeasuredGeometry? Measure(ModelDoc2 model)
    {
        if (model is not PartDoc part || part.GetBodies2((int)swBodyType_e.swSolidBody, true) is not object[] { Length: > 0 } bodies)
        {
            return null;
        }

        double volumeM3 = 0;
        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        foreach (var body in bodies.Cast<Body2>())
        {
            volumeM3 += ((double[])body.GetMassProperties(1.0))[3];
            minX = Math.Min(minX, Extreme(body, -1, 0, 0).X);
            maxX = Math.Max(maxX, Extreme(body, 1, 0, 0).X);
            minY = Math.Min(minY, Extreme(body, 0, -1, 0).Y);
            maxY = Math.Max(maxY, Extreme(body, 0, 1, 0).Y);
            minZ = Math.Min(minZ, Extreme(body, 0, 0, -1).Z);
            maxZ = Math.Max(maxZ, Extreme(body, 0, 0, 1).Z);
        }

        const double Mm3PerM3 = 1e9;
        return new MeasuredGeometry(
            volumeM3 * Mm3PerM3,
            new Box3(Units.MetresToMm(minX), Units.MetresToMm(minY), Units.MetresToMm(minZ),
                     Units.MetresToMm(maxX), Units.MetresToMm(maxY), Units.MetresToMm(maxZ)),
            bodies.Length,
            bodies.Cast<Body2>().Sum(CountShells));
    }

    /// <summary>Groups of faces joined edge to edge. SOLIDWORKS has no direct count; a body with a sealed
    /// cavity has one group for the outside and one for each cavity.</summary>
    private static int CountShells(Body2 body)
    {
        var faces = ((object[])body.GetFaces()).Cast<Face2>().ToList();
        // Number the faces so a neighbour can be recognised with one call, not a search (this was the
        // slowest step of a build).
        for (var i = 0; i < faces.Count; i++)
        {
            faces[i].SetFaceId(i + 1);
        }

        var group = Enumerable.Range(0, faces.Count).ToArray();
        int Root(int i) => group[i] == i ? i : group[i] = Root(group[i]);
        for (var i = 0; i < faces.Count; i++)
        {
            if (faces[i].GetEdges() is not object[] edges)
            {
                continue;
            }

            foreach (var other in edges.Cast<Edge>().SelectMany(e => (object[])e.GetTwoAdjacentFaces2()).OfType<Face2>())
            {
                var j = other.GetFaceId() - 1;
                if (j >= 0 && j < faces.Count)
                {
                    group[Root(i)] = Root(j);
                }
            }
        }

        return Enumerable.Range(0, faces.Count).Select(Root).Distinct().Count();
    }

    private static (double X, double Y, double Z) Extreme(Body2 body, double dx, double dy, double dz)
    {
        if (!body.GetExtremePoint(dx, dy, dz, out var x, out var y, out var z))
        {
            throw new CadException("measure", "SOLIDWORKS could not measure the body extents.");
        }

        return (x, y, z);
    }
}
