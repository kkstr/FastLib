using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FastenerStudio.Core.Macros;
using Inventor;
using static FastenerStudio.Cad.Inventor.Macros.InventorMacros;
using File = System.IO.File;
using IOPath = System.IO.Path;

namespace FastenerStudio.Cad.Inventor.Macros;

/// <summary>Part, sketch, property and rebuild macros.</summary>
internal static class ModelMacros
{
    public static IReadOnlyList<InventorMacro> All { get; } =
    [
        Port("rename-features-sequentially",
            "Numbers the features, sketches and work features of the active part or assembly in order, keeping their names: Sketch21 becomes Sketch1 for the first sketch.",
            "Open a part or an assembly and run it. Only names that end in a number are changed, so XY Plane stays as it is. Names are matched without regard to case.",
            [Flag("Include sketches", true, "Number sketches too.")],
            [], RenameSequentially),

        Port("rename-features-by-type-name",
            "Renames every feature of the active part after its kind: Extrude1, Extrude2, Fillet1, and so on.",
            "Open a part and run it. Each kind of feature is numbered on its own, in tree order. It is handy for bringing parts from another language or an old template to the same names.",
            [Flag("Include sketches", true, "Rename sketches (Sketch1, Sketch2...) as well.")],
            [], RenameByType),

        Port("hide-all-sketches",
            "Hides or shows every sketch of the active part or assembly.",
            "Open a part or an assembly and run it. In an assembly only the assembly’s own sketches are changed, not those inside its components.",
            [Flag("Hide", true, "Untick to show them all instead.")],
            [], HideSketches),

        Port("export-point-coordinates",
            "Writes the points of the selected sketch to a CSV file: X, Y, Z in the model’s space.",
            "Select a sketch in the browser, or finish editing one, and run it. The file has one row per point.",
            [
                Choice("Unit", "mm", "The unit of the coordinates.", Units),
                Flag("Model space", true, "Untick to give the coordinates in the sketch’s own plane (Z is then 0)."),
                Flag("Free points only", false, "Leave out points that are the end of a line or an arc."),
                Text("Output file", "", "Where to write it. Empty: beside the document, named after the sketch."),
            ],
            [WritesFiles], ExportSketchPoints),

        Port("sort",
            "Sorts the custom iProperties of the active document by name, numbers in their natural order (Item2 before Item10).",
            "Open a document and run it. Each property is removed and put back in order with its value, so it asks for no confirmation but briefly deletes them.",
            [Flag("Ascending", true, "Untick for descending.")],
            [DeletesThings], SortProperties),

        Port("rebuild",
            "Rebuilds the active document, can hide everything that isn’t geometry, and brings the view to the home view.",
            "Open a document and run it.",
            [
                Flag("Rebuild", true, "Update the whole model."),
                Flag("Hide work features and sketches", false, "Hide planes, axes, points and sketches."),
                Flag("Home view and fit", true, "Show the home (isometric) view, zoomed to fit."),
            ],
            [], Rebuild),
    ];

    private static readonly Regex Numbered = new(@"^(?<base>.*?)(?<n>\d+)$", RegexOptions.Compiled);

    /// <summary>Gives each item the name its kind says, numbered 1, 2, 3 in order. Every name goes through a
    /// temporary one first, so no two ever clash.</summary>
    private static int Rename(IReadOnlyList<(Action<string> Set, string BaseName)> items)
    {
        var seed = Guid.NewGuid().ToString("N")[..6];
        for (var i = 0; i < items.Count; i++)
        {
            items[i].Set($"~{seed}{i}");
        }

        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (set, baseName) in items)
        {
            counts[baseName] = counts.GetValueOrDefault(baseName) + 1;
            set(baseName + counts[baseName].ToString(CultureInfo.InvariantCulture));
        }

        return items.Count;
    }

    /// <summary>The features, and the sketches, of a part or assembly, in tree order of their kinds.</summary>
    private static (IReadOnlyList<(string Name, Action<string> Set, string Kind)> Features, IReadOnlyList<(string Name, Action<string> Set)> Sketches)
        Browse(Document document)
    {
        var features = new List<(string, Action<string>, string)>();
        var sketches = new List<(string, Action<string>)>();
        switch (document)
        {
            case PartDocument part:
                foreach (PartFeature f in part.ComponentDefinition.Features)
                {
                    var feature = f;
                    features.Add((feature.Name, n => feature.Name = n, KindOf(feature.Type)));
                }

                foreach (PlanarSketch s in part.ComponentDefinition.Sketches)
                {
                    var sketch = s;
                    sketches.Add((sketch.Name, n => sketch.Name = n));
                }

                foreach (Sketch3D s in part.ComponentDefinition.Sketches3D)
                {
                    var sketch = s;
                    sketches.Add((sketch.Name, n => sketch.Name = n));
                }

                break;
            case AssemblyDocument assembly:
                foreach (dynamic f in assembly.ComponentDefinition.Features)
                {
                    var feature = f;
                    features.Add(((string)feature.Name, n => feature.Name = n, KindOf((ObjectTypeEnum)feature.Type)));
                }

                foreach (PlanarSketch s in assembly.ComponentDefinition.Sketches)
                {
                    var sketch = s;
                    sketches.Add((sketch.Name, n => sketch.Name = n));
                }

                break;
            default:
                throw new MacroException("Open a part or an assembly first.");
        }

        return (features, sketches);
    }

    /// <summary>"kRectangularPatternFeatureObject" -> "Rectangular Pattern".</summary>
    internal static string KindOf(ObjectTypeEnum type)
    {
        var name = Regex.Replace(type.ToString(), "^k|(Feature)?Object$", "");
        name = Regex.Replace(name, "(?<=[a-z0-9])(?=[A-Z])", " ");
        return name switch
        {
            "Extrude" => "Extrusion",
            "Revolve" => "Revolution",
            _ => name,
        };
    }

    private static string RenameSequentially(MacroContext c)
    {
        var (features, sketches) = Browse(c.Active);
        var items = new List<(Action<string> Set, string BaseName)>();
        foreach (var (name, set, _) in features)
        {
            if (Numbered.Match(name) is { Success: true } m)
            {
                items.Add((set, m.Groups["base"].Value));
            }
        }

        if (c.Flag("Include sketches"))
        {
            foreach (var (name, set) in sketches)
            {
                if (Numbered.Match(name) is { Success: true } m)
                {
                    items.Add((set, m.Groups["base"].Value));
                }
            }
        }

        return items.Count == 0 ? "Nothing to rename: no feature has a number at the end of its name." : $"Renamed {Rename(items)} features in sequence.";
    }

    private static string RenameByType(MacroContext c)
    {
        var (features, sketches) = Browse(c.Active);
        var items = features.Select(f => (f.Set, f.Kind)).ToList();
        if (c.Flag("Include sketches"))
        {
            items.AddRange(sketches.Select(s => (s.Set, "Sketch")));
        }

        return items.Count == 0 ? "The document has no features." : $"Renamed {Rename(items)} features after their kind.";
    }

    private static string HideSketches(MacroContext c)
    {
        var visible = !c.Flag("Hide");
        var count = 0;
        switch (c.Active)
        {
            case PartDocument part:
                foreach (PlanarSketch s in part.ComponentDefinition.Sketches)
                {
                    s.Visible = visible;
                    count++;
                }

                foreach (Sketch3D s in part.ComponentDefinition.Sketches3D)
                {
                    s.Visible = visible;
                    count++;
                }

                break;
            case AssemblyDocument assembly:
                foreach (PlanarSketch s in assembly.ComponentDefinition.Sketches)
                {
                    s.Visible = visible;
                    count++;
                }

                break;
            default:
                throw new MacroException("Open a part or an assembly first.");
        }

        return count == 0 ? "There are no sketches." : $"{(visible ? "Showed" : "Hid")} {count} sketches.";
    }

    private static string ExportSketchPoints(MacroContext c)
    {
        var unit = c.Text("Unit");
        var modelSpace = c.Flag("Model space");
        var freeOnly = c.Flag("Free points only");
        var rows = new List<string> { $"X ({unit}),Y ({unit}),Z ({unit})" };
        string name;
        object sketch = c.Selected<PlanarSketch>().FirstOrDefault() as object
            ?? c.Selected<Sketch3D>().FirstOrDefault() as object
            ?? (c.App.ActiveEditObject is PlanarSketch or Sketch3D ? c.App.ActiveEditObject : null)
            ?? throw new MacroException("Select a sketch first (in the browser), or finish editing it.");

        string Number(double cm) => FromCm(cm, unit).ToString("0.######", CultureInfo.InvariantCulture);

        switch (sketch)
        {
            case PlanarSketch planar:
                name = planar.Name;
                var move = planar.SketchToModelTransform;
                foreach (SketchPoint p in planar.SketchPoints)
                {
                    if (freeOnly && p.AttachedEntities.Count > 0)
                    {
                        continue;
                    }

                    var at = c.App.TransientGeometry.CreatePoint(p.Geometry.X, p.Geometry.Y, 0);
                    if (modelSpace)
                    {
                        at.TransformBy(move);
                    }

                    rows.Add($"{Number(at.X)},{Number(at.Y)},{Number(at.Z)}");
                }

                break;
            case Sketch3D three:
                name = three.Name;
                foreach (SketchPoint3D p in three.SketchPoints3D)
                {
                    if (freeOnly && p.AttachedEntities.Count > 0)
                    {
                        continue;
                    }

                    rows.Add($"{Number(p.Geometry.X)},{Number(p.Geometry.Y)},{Number(p.Geometry.Z)}");
                }

                break;
            default:
                throw new MacroException("Select a sketch first.");
        }

        if (rows.Count == 1)
        {
            throw new MacroException($"{name} has no points to export.");
        }

        var given = c.Text("Output file");
        var path = given.Length > 0 ? given : IOPath.Combine(c.Folder(""), $"{c.ActiveName}-{name}.csv");
        if (!Directory.Exists(IOPath.GetDirectoryName(IOPath.GetFullPath(path))))
        {
            throw new MacroException($"The folder for {path} doesn’t exist.");
        }

        File.WriteAllLines(path, rows, Encoding.UTF8);
        return $"Wrote {rows.Count - 1} points of {name} to {path}.";
    }

    private static string SortProperties(MacroContext c)
    {
        var set = c.Active.PropertySets["Inventor User Defined Properties"];
        var held = new List<(string Name, object Value, string Expression)>();
        foreach (Property p in set)
        {
            held.Add((p.Name, p.Value, p.Expression));
        }

        if (held.Count < 2)
        {
            return "There is nothing to sort: the document has fewer than two custom properties.";
        }

        var order = StringComparer.Create(CultureInfo.CurrentCulture, CompareOptions.NumericOrdering | CompareOptions.IgnoreCase);
        var sorted = (c.Flag("Ascending") ? held.OrderBy(h => h.Name, order) : held.OrderByDescending(h => h.Name, order)).ToList();
        if (sorted.SequenceEqual(held))
        {
            return "The custom properties were already in order.";
        }

        foreach (var (name, _, _) in held)
        {
            set[name].Delete();
        }

        foreach (var (name, value, expression) in sorted)
        {
            var added = set.Add(value, name);
            if (expression.Length > 0)
            {
                added.Expression = expression;
            }
        }

        return $"Sorted {sorted.Count} custom properties.";
    }

    private static string Rebuild(MacroContext c)
    {
        var document = c.Active;
        if (c.Flag("Rebuild"))
        {
            document.Update2(true);
            c.Say("Rebuilt the model.");
        }

        if (c.Flag("Hide work features and sketches"))
        {
            var seen = document switch
            {
                PartDocument p => p.ObjectVisibility,
                AssemblyDocument a => a.ObjectVisibility,
                _ => throw new MacroException("Open a part or an assembly to hide its work features."),
            };
            seen.AllWorkFeatures = false;
            seen.Sketches = false;
            seen.Sketches3D = false;
            c.Say("Hid work features and sketches.");
        }

        if (c.Flag("Home view and fit") && c.App.ActiveView is { } view)
        {
            view.GoHome();
            view.Fit();
            c.Say("Showed the home view.");
        }

        return c.Report("Nothing was asked for.");
    }
}
