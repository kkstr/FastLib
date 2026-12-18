using System.Globalization;
using System.Text;
using FastenerStudio.Core.Macros;
using Inventor;
using static FastenerStudio.Cad.Inventor.Macros.InventorMacros;
using File = System.IO.File;
using IOPath = System.IO.Path;

namespace FastenerStudio.Cad.Inventor.Macros;

/// <summary>Drawing macros that read dimensions, scales, layers and properties.</summary>
internal static class DrawingDataMacros
{
    public static IReadOnlyList<InventorMacro> All { get; } =
    [
        Port("export-dimensions",
            "Writes every dimension of the active drawing to a CSV file: its sheet, value, text and where it sits.",
            "Open a drawing and run it.",
            [
                Choice("Unit", "mm", "The unit of the positions.", Units),
                Text("Output file", "", "Where to write it. Empty: beside the drawing, named after it."),
            ],
            [WritesFiles], ExportDimensions),

        Port("views-size-based-scale",
            "Sets the scale of the views whose size falls in a range.",
            "Open a drawing and run it. A view’s size is its longer side on the sheet. Scale is written as 1:2, 2:1 or 1.",
            [
                Number("Smallest", 0, "Views at least this big (mm)."),
                Number("Largest", 100, "Views at most this big (mm)."),
                Text("Scale", "1:1", "The scale to give them."),
                Flag("Base views only", true, "Leave projected and other dependent views to follow their base view."),
                Flag("All sheets", false, "Untick to change only the active sheet."),
            ],
            [], RescaleViews),

        Port("copy-view-properties",
            "Copies iProperties from the model a view shows into the drawing’s own custom properties.",
            "Select a view, or leave nothing selected to use the first view of the active sheet, and run it.",
            [Text("Properties", "Description", "Names, separated by commas.")],
            [], CopyViewProperties),

        Port("copy-drawing-paths",
            "Lists the drawings that go with the active part or assembly (and everything in it), one path to a line.",
            "Open a saved part or assembly and run it. Looks beside each file for a drawing of the same name (.idw or .dwg), and in the folder given.",
            [Text("Folder", "", "Look here too.")],
            [], DrawingPaths),

        Port("clear-layer",
            "Deletes everything on one layer of the active drawing: notes, dimensions and sketch geometry.",
            "Open a drawing and run it.",
            [Text("Layer", "", "The layer’s name. Required.")],
            [DeletesThings], ClearLayer),

        Port("change-layer-selected-drawing-objects",
            "Moves the selected notes, dimensions and sketch geometry of a drawing to another layer.",
            "Select the objects, then run it. The layer has to exist.",
            [Text("Layer", "", "The layer to move them to. Required.")],
            [], ChangeLayer),
    ];

    private static IEnumerable<Sheet> SheetsToUse(DrawingDocument drawing, bool all)
    {
        if (!all)
        {
            yield return drawing.ActiveSheet;
            yield break;
        }

        foreach (Sheet s in drawing.Sheets)
        {
            yield return s;
        }
    }

    private static double Mm(double cm) => cm * 10;

    private static string ExportDimensions(MacroContext c)
    {
        var drawing = c.ActiveAs<DrawingDocument>("a drawing");
        var unit = c.Text("Unit");
        var given = c.Text("Output file");
        var file = given.Length > 0 ? given : IOPath.Combine(c.Folder("Output file"), c.ActiveName + "-dimensions.csv");
        var text = new StringBuilder("Sheet,Type,Value,Text,X,Y\n");
        var count = 0;
        foreach (Sheet sheet in drawing.Sheets)
        {
            foreach (DrawingDimension dimension in sheet.DrawingDimensions)
            {
                var at = dimension.Text.Origin;
                var value = "";
                try
                {
                    value = FromCm(dimension.ModelValue, unit).ToString("0.####", CultureInfo.InvariantCulture);
                }
                catch (System.Runtime.InteropServices.COMException)
                {
                    // an angular or ordinate dimension may not have a length
                }

                text.Append(Csv(sheet.Name)).Append(',')
                    .Append(Csv(dimension.Type.ToString().Replace("kDimension", "").Replace("kAngular", "Angular"))).Append(',')
                    .Append(value).Append(',')
                    .Append(Csv(dimension.Text.Text)).Append(',')
                    .Append(FromCm(at.X, unit).ToString("0.###", CultureInfo.InvariantCulture)).Append(',')
                    .Append(FromCm(at.Y, unit).ToString("0.###", CultureInfo.InvariantCulture)).Append('\n');
                count++;
            }
        }

        File.WriteAllText(file, text.ToString(), new UTF8Encoding(false));
        return $"Wrote {count} dimensions to {file}.";
    }

    private static double ParseScale(string text)
    {
        var parts = text.Split(':', StringSplitOptions.TrimEntries);
        if (parts.Length is 1 or 2
            && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && a > 0
            && (parts.Length == 1 || (double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var b) && b > 0)))
        {
            return parts.Length == 1 ? a : a / double.Parse(parts[1], CultureInfo.InvariantCulture);
        }

        throw new MacroException($"“{text}” isn’t a scale: write 1:2, 2:1 or 1.");
    }

    private static string RescaleViews(MacroContext c)
    {
        var drawing = c.ActiveAs<DrawingDocument>("a drawing");
        var scale = ParseScale(c.Text("Scale"));
        var smallest = c.Number("Smallest");
        var largest = c.Number("Largest");
        if (smallest > largest)
        {
            throw new MacroException("“Smallest” is bigger than “Largest”.");
        }

        var set = new List<string>();
        foreach (var sheet in SheetsToUse(drawing, c.Flag("All sheets")))
        {
            foreach (DrawingView view in sheet.DrawingViews)
            {
                var size = Mm(Math.Max(view.Width, view.Height));
                if (size < smallest || size > largest)
                {
                    continue;
                }

                if (c.Flag("Base views only") && view.ParentView is not null)
                {
                    continue;
                }

                view.Scale = scale;
                set.Add(view.Name);
            }
        }

        return set.Count == 0 ? "No view is in that size range." : $"Set the scale of {set.Count} views: {string.Join(", ", set)}.";
    }

    private static string CopyViewProperties(MacroContext c)
    {
        var drawing = c.ActiveAs<DrawingDocument>("a drawing");
        var view = c.Selected<DrawingView>().FirstOrDefault()
            ?? (drawing.ActiveSheet.DrawingViews.Count > 0 ? drawing.ActiveSheet.DrawingViews[1] : null)
            ?? throw new MacroException("The sheet has no view.");
        var model = (Document)view.ReferencedDocumentDescriptor.ReferencedDocument;
        var names = c.Text("Properties").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (names.Length == 0)
        {
            throw new MacroException("Give the property names to copy.");
        }

        var custom = drawing.PropertySets["Inventor User Defined Properties"];
        var copied = new List<string>();
        var missing = new List<string>();
        foreach (var name in names)
        {
            string? value = null;
            foreach (PropertySet set in model.PropertySets)
            {
                foreach (Property p in set)
                {
                    if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && ((object?)p.Value)?.ToString() is { Length: > 0 } v)
                    {
                        value = v;
                    }
                }

                if (value is not null)
                {
                    break;
                }
            }

            if (value is null)
            {
                missing.Add(name);
                continue;
            }

            try
            {
                custom[name].Value = value;
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                custom.Add(value, name);
            }

            copied.Add(name);
        }

        return $"Copied {copied.Count} properties from {IOPath.GetFileName(model.FullFileName)}."
            + (missing.Count > 0 ? $"\nThe model has no value for: {string.Join(", ", missing)}." : "");
    }

    private static string DrawingPaths(MacroContext c)
    {
        var active = c.Active;
        var files = new List<string>();
        switch (active)
        {
            case PartDocument or AssemblyDocument when active.FullFileName.Length == 0 || !IOPath.IsPathRooted(active.FullFileName):
                throw new MacroException("Save the document first.");
            case PartDocument:
                files.Add(active.FullFileName);
                break;
            case AssemblyDocument assembly:
                files.Add(assembly.FullFileName);
                foreach (Document d in assembly.AllReferencedDocuments)
                {
                    files.Add(d.FullFileName);
                }

                break;
            default:
                throw new MacroException("Open a part or an assembly first.");
        }

        var extra = c.Text("Folder");
        var found = files.Select(f => SelectionMacros.DrawingFor(f, extra)).Where(d => d is not null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return found.Count == 0 ? "There is no drawing beside any of them." : $"{found.Count} drawings:\n{string.Join("\n", found)}";
    }

    private static dynamic LayerNamed(DrawingDocument drawing, string name)
    {
        if (name.Length == 0)
        {
            throw new MacroException("Give the layer’s name.");
        }

        foreach (Layer layer in drawing.StylesManager.Layers)
        {
            if (string.Equals(layer.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return layer;
            }
        }

        throw new MacroException($"The drawing has no layer “{name}”.");
    }

    private static string ClearLayer(MacroContext c)
    {
        var drawing = c.ActiveAs<DrawingDocument>("a drawing");
        var layer = (Layer)LayerNamed(drawing, c.Text("Layer"));
        var count = 0;
        foreach (Sheet sheet in drawing.Sheets)
        {
            foreach (var item in sheet.DrawingNotes.GeneralNotes.Cast<GeneralNote>().Where(n => ((Layer)n.Layer).Name == layer.Name).ToList())
            {
                item.Delete();
                count++;
            }

            foreach (var item in sheet.DrawingDimensions.Cast<DrawingDimension>().Where(d => ((Layer)d.Layer).Name == layer.Name).ToList())
            {
                item.Delete();
                count++;
            }

            foreach (DrawingSketch sketch in sheet.Sketches)
            {
                foreach (var item in sketch.SketchEntities.Cast<SketchEntity>().Where(e => ((Layer)e.Layer).Name == layer.Name).ToList())
                {
                    item.Delete();
                    count++;
                }
            }
        }

        return count == 0 ? $"Nothing is on the layer {layer.Name}." : $"Deleted {count} objects from the layer {layer.Name}.";
    }

    private static string ChangeLayer(MacroContext c)
    {
        var drawing = c.ActiveAs<DrawingDocument>("a drawing");
        var layer = (Layer)LayerNamed(drawing, c.Text("Layer"));
        var moved = 0;
        foreach (var item in drawing.SelectSet.Cast<object>().ToList())
        {
            switch (item)
            {
                case GeneralNote n:
                    n.Layer = layer;
                    break;
                case DrawingDimension d:
                    d.Layer = layer;
                    break;
                case SketchEntity e:
                    e.Layer = layer;
                    break;
                default:
                    continue;
            }

            moved++;
        }

        return moved == 0
            ? "Select notes, dimensions or sketch geometry first."
            : $"Moved {moved} objects to the layer {layer.Name}.";
    }
}
