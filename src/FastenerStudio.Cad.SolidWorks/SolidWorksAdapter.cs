using System.Globalization;
using System.Runtime.InteropServices;
using FastenerStudio.Core;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Recipes;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace FastenerStudio.Cad.SolidWorks;

/// <summary>
/// SOLIDWORKS over COM. Not thread-safe: call from one thread (the app runs it on a dedicated STA thread).
/// Lessons from the VBA macros (docs/vba-porting-notes.md) apply: API units are metres, base planes are
/// found by feature order, sketches use AddToDB with coincident ends merged explicitly, nothing is
/// selected by screen coordinates, and nothing is saved automatically.
/// </summary>
public sealed class SolidWorksAdapter : ICadAdapter
{
    private const string ProgId = "SldWorks.Application";
    private const int RightPlaneIndex = 3; // 1 = Front, 2 = Top, 3 = Right in every template language
    private const double PointMatchMetres = 1e-9;

    private ISldWorks? _app;

    public string Name => "SOLIDWORKS";

    public CadConnectionInfo GetStatus()
    {
        var app = Attach(startIfNotRunning: false);
        return app is null
            ? new CadConnectionInfo(false, Name, null, "SOLIDWORKS is not running.")
            : Connected(app);
    }

    public CadConnectionInfo Connect()
    {
        var app = Attach(startIfNotRunning: true)
            ?? throw new CadException("connect", "SOLIDWORKS did not start.");
        return Connected(app);
    }

    public CadBuildResult Build(PartRecipe recipe)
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
        try
        {
            var template = FindPartTemplate(app);
            var model = app.NewDocument(template, 0, 0, 0) as ModelDoc2
                ?? throw new CadException(step, $"SOLIDWORKS could not create a part from the template '{template}'.");

            foreach (var op in recipe.Operations)
            {
                switch (op)
                {
                    case RevolveProfile revolve:
                        Revolve(app, model, revolve, s => step = s);
                        break;
                    default:
                        throw new CadException(op.Name, $"'{op.GetType().Name}' is not supported by the SOLIDWORKS adapter yet.");
                }
            }

            step = "custom properties";
            var properties = model.Extension.CustomPropertyManager[""];
            foreach (var (name, value) in recipe.Properties)
            {
                var result = properties.Add3(name, (int)swCustomInfoType_e.swCustomInfoText, value,
                    (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
                if (result != (int)swCustomInfoAddResult_e.swCustomInfoAddResult_AddedOrChanged)
                {
                    warnings.Add($"Custom property '{name}' was not written (code {result}).");
                }
            }

            step = "rebuild";
            model.ClearSelection2(true);
            model.ForceRebuild3(false);
            model.ShowNamedView2("*Isometric", (int)swStandardViews_e.swIsometricView);
            model.ViewZoomtofit2();

            step = "measure";
            var measured = Measure(model);
            if (measured is null)
            {
                warnings.Add("The part has no solid body.");
            }

            return new CadBuildResult(model.GetTitle(), measured, warnings);
        }
        catch (COMException ex)
        {
            throw new CadException(step, $"SOLIDWORKS reported an error: {ex.Message}", ex);
        }
    }

    private ISldWorks? Attach(bool startIfNotRunning)
    {
        if (_app is not null && IsAlive(_app))
        {
            return _app;
        }

        _app = null;
        var instance = ComInterop.GetActiveObject(ProgId);
        if (instance is null && startIfNotRunning)
        {
            var type = Type.GetTypeFromProgID(ProgId)
                ?? throw new CadException("connect", "SOLIDWORKS is not installed (SldWorks.Application is not registered).");
            instance = Activator.CreateInstance(type);
        }

        if (instance is not ISldWorks app)
        {
            return null;
        }

        if (startIfNotRunning)
        {
            app.Visible = true;
            app.UserControl = true; // keep SOLIDWORKS open when this app exits
        }

        _app = app;
        return app;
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
    private static void Revolve(ISldWorks app, ModelDoc2 model, RevolveProfile op, Action<string> setStep)
    {
        setStep($"{op.Name}: sketch on Right Plane");
        var plane = GetBasePlane(model, RightPlaneIndex)
            ?? throw new CadException($"{op.Name}: sketch", "The part template has no Right Plane (3rd reference plane).");

        model.ClearSelection2(true);
        plane.Select2(false, 0);
        var sketcher = model.SketchManager;
        sketcher.InsertSketch(true);
        sketcher.AddToDB = true; // no snapping / inference
        try
        {
            var side = SketchXPerModelZ(app, (Sketch)sketcher.ActiveSketch);
            double X(double zMm) => side * Units.MmToMetres(zMm);
            double Y(double rMm) => Units.MmToMetres(rMm);

            var zFar = op.Points.MaxBy(p => Math.Abs(p.Z)).Z;
            if (Math.Abs(zFar) < 1e-3)
            {
                zFar = 1;
            }

            _ = sketcher.CreateCenterLine(0, 0, 0, X(zFar), 0, 0)
                ?? throw new CadException($"{op.Name}: sketch", "Could not draw the axis centreline.");

            var segments = new SketchSegment[op.Points.Count];
            for (var i = 0; i < op.Points.Count; i++)
            {
                var p = op.Points[i];
                var q = op.Points[(i + 1) % op.Points.Count];
                segments[i] = sketcher.CreateLine(X(p.Z), Y(p.R), 0, X(q.Z), Y(q.R), 0)
                    ?? throw new CadException($"{op.Name}: sketch", $"Could not draw profile segment {i}.");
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
            Merge: true, UseFeatScope: true, UseAutoSelect: true)
            ?? throw new CadException($"{op.Name}: revolve", "SOLIDWORKS could not revolve the profile.");

        TryRename(feature, op.Name);
        TryRename(sketchFeature, $"{op.Name} Sketch");
        model.ClearSelection2(true);
    }

    /// <summary>+1 if sketch X points along model +Z, -1 if along -Z.</summary>
    private static int SketchXPerModelZ(ISldWorks app, Sketch sketch)
    {
        var math = (MathUtility)app.GetMathUtility();
        var transform = sketch.ModelToSketchTransform;
        double[] ToSketch(double[] modelPoint) =>
            (double[])((MathPoint)((MathPoint)math.CreatePoint(modelPoint)).MultiplyTransform(transform)).ArrayData;

        var origin = ToSketch([0, 0, 0]);
        var alongZ = ToSketch([0, 0, 1]);
        var dx = alongZ[0] - origin[0];
        var dy = alongZ[1] - origin[1];
        if (Math.Abs(Math.Abs(dx) - 1) > 1e-6 || Math.Abs(dy) > 1e-6)
        {
            throw new CadException("sketch orientation",
                "The template's Right Plane does not contain the model Z axis; this template is not supported.");
        }

        return Math.Sign(dx);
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
        }

        for (var a = 0; a < ends.Count; a++)
        {
            for (var b = a + 1; b < ends.Count; b++)
            {
                var (segA, p) = ends[a];
                var (segB, q) = ends[b];
                if (segA != segB && Math.Abs(p.X - q.X) < PointMatchMetres && Math.Abs(p.Y - q.Y) < PointMatchMetres)
                {
                    model.ClearSelection2(true);
                    p.Select4(false, null);
                    q.Select4(true, null);
                    model.SketchAddConstraints("sgMERGEPOINTS");
                }
            }
        }

        model.ClearSelection2(true);
    }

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

    /// <summary>Volume and exact extents of all solid bodies, in mm.</summary>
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
            bodies.Length);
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
