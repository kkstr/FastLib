using FastenerStudio.Core.Macros;
using Inventor;
using static FastenerStudio.Cad.Inventor.Macros.InventorMacros;
using File = System.IO.File;
using IOPath = System.IO.Path;

namespace FastenerStudio.Cad.Inventor.Macros;

/// <summary>Macros that select things, group them in the browser, or open the document beside one.</summary>
internal static class SelectionMacros
{
    private static readonly string[] DrawingExtensions = [".idw", ".dwg"];

    private static readonly string[] Standard = ["XY Plane", "XZ Plane", "YZ Plane", "X Axis", "Y Axis", "Z Axis", "Origin"];

    public static IReadOnlyList<InventorMacro> All { get; } =
    [
        Port("select-features-by-type",
            "Selects every feature of one kind in the active part or assembly: all the fillets, all the extrusions, all the sketches.",
            "Open a part or an assembly and run it. If nothing of that kind is there, the kinds it does have are listed.",
            [
                Text("Kind", "Fillet", "The kind of feature: Extrusion, Revolution, Fillet, Chamfer, Hole, Sketch..."),
                Flag("Add to the selection", false, "Keep what is already selected."),
            ],
            [], SelectByKind),

        Port("select-standard-ref-geometry",
            "Selects one of the origin planes, axes or the origin point.",
            "Open a part or an assembly and run it.",
            [Choice("Select", "XY Plane", "What to select.", Standard)],
            [], SelectStandard),

        Port("move-to-folder",
            "Puts the selected components into a new folder in the assembly’s browser.",
            "Select components in the graphics window or the browser, then run it.",
            [Text("Folder name", "Group", "The new folder’s name.")],
            [], MoveToFolder),

        Port("move-suppressed-to-folder",
            "Puts the suppressed constraints of the active assembly into a folder in the browser.",
            "Open an assembly and run it.",
            [Text("Folder name", "Suppressed mates", "The new folder’s name.")],
            [], MoveSuppressed),

        Port("open-associated-drawing",
            "Opens the drawing that sits beside each selected component: the same name, ending .idw or .dwg.",
            "Select components and run it. Inventor doesn’t record which drawing belongs to a part, so it looks for one of the same name in the part’s folder, or in the folder given.",
            [Text("Folder", "", "Look here too.")],
            [], OpenDrawings),

        Port("open-referenced-model",
            "Opens the part or assembly that a drawing view shows.",
            "Select a view in the drawing, or leave nothing selected to use the first view of the sheet, then run it.",
            [],
            [], OpenReferenced),
    ];

    private static string Normal(string text) => text.Replace(" ", "").ToUpperInvariant();

    private static string SelectByKind(MacroContext c)
    {
        var document = c.Active;
        var wanted = Normal(c.Text("Kind"));
        var found = new List<object>();
        var kinds = new SortedSet<string>();
        void Look(string kind, object item)
        {
            kinds.Add(kind);
            if (Normal(kind) == wanted)
            {
                found.Add(item);
            }
        }

        switch (document)
        {
            case PartDocument part:
                foreach (PartFeature f in part.ComponentDefinition.Features)
                {
                    Look(ModelMacros.KindOf(f.Type), f);
                }

                foreach (PlanarSketch s in part.ComponentDefinition.Sketches)
                {
                    Look("Sketch", s);
                }

                foreach (Sketch3D s in part.ComponentDefinition.Sketches3D)
                {
                    Look("3D Sketch", s);
                }

                break;
            case AssemblyDocument assembly:
                foreach (dynamic f in assembly.ComponentDefinition.Features)
                {
                    Look(ModelMacros.KindOf((ObjectTypeEnum)f.Type), (object)f);
                }

                foreach (PlanarSketch s in assembly.ComponentDefinition.Sketches)
                {
                    Look("Sketch", s);
                }

                break;
            default:
                throw new MacroException("Open a part or an assembly first.");
        }

        if (found.Count == 0)
        {
            throw new MacroException(kinds.Count == 0 ? "This document has no features." : $"There is no “{c.Text("Kind")}”. This document has: {string.Join(", ", kinds)}.");
        }

        if (!c.Flag("Add to the selection"))
        {
            document.SelectSet.Clear();
        }

        foreach (var item in found)
        {
            document.SelectSet.Select(item);
        }

        return $"Selected {found.Count} × {c.Text("Kind")}.";
    }

    private static string SelectStandard(MacroContext c)
    {
        var which = c.Text("Select");
        var index = Array.IndexOf(Standard, which);
        dynamic definition = c.Active switch
        {
            PartDocument p => p.ComponentDefinition,
            AssemblyDocument a => a.ComponentDefinition,
            _ => throw new MacroException("Open a part or an assembly first."),
        };

        // Origin planes 1 = YZ, 2 = XZ, 3 = XY; axes 1 = X, 2 = Y, 3 = Z; the origin point is 1
        object item = index switch
        {
            0 => definition.WorkPlanes[3],
            1 => definition.WorkPlanes[2],
            2 => definition.WorkPlanes[1],
            3 => definition.WorkAxes[1],
            4 => definition.WorkAxes[2],
            5 => definition.WorkAxes[3],
            _ => definition.WorkPoints[1],
        };
        c.Active.SelectSet.Clear();
        c.Active.SelectSet.Select(item);
        return $"Selected the {which}.";
    }

    private static string MoveToFolder(MacroContext c)
    {
        var assembly = c.ActiveAs<AssemblyDocument>("an assembly");
        var picked = c.Selected<ComponentOccurrence>();
        if (picked.Count == 0)
        {
            throw new MacroException("Select components first.");
        }

        var pane = assembly.BrowserPanes.ActivePane;
        var nodes = c.App.TransientObjects.CreateObjectCollection();
        foreach (var occurrence in picked)
        {
            nodes.Add(pane.GetBrowserNodeFromObject(occurrence));
        }

        pane.AddBrowserFolder(c.Text("Folder name"), nodes);
        return $"Put {picked.Count} components into the folder {c.Text("Folder name")}.";
    }

    private static string MoveSuppressed(MacroContext c)
    {
        var assembly = c.ActiveAs<AssemblyDocument>("an assembly");
        var pane = assembly.BrowserPanes.ActivePane;
        var nodes = c.App.TransientObjects.CreateObjectCollection();
        foreach (AssemblyConstraint constraint in assembly.ComponentDefinition.Constraints)
        {
            if (constraint.Suppressed)
            {
                nodes.Add(pane.GetBrowserNodeFromObject(constraint));
            }
        }

        if (nodes.Count == 0)
        {
            return "No constraint is suppressed.";
        }

        pane.AddBrowserFolder(c.Text("Folder name"), nodes);
        return $"Put {nodes.Count} suppressed constraints into the folder {c.Text("Folder name")}.";
    }

    /// <summary>The drawing of a model: same name, .idw or .dwg, beside it or in the extra folder.</summary>
    internal static string? DrawingFor(string modelPath, string extra)
    {
        var stem = IOPath.GetFileNameWithoutExtension(modelPath);
        return new[] { IOPath.GetDirectoryName(modelPath)!, extra }
            .Where(Directory.Exists)
            .SelectMany(d => DrawingExtensions.Select(e => IOPath.Combine(d, stem + e)))
            .FirstOrDefault(File.Exists);
    }

    private static string OpenDrawings(MacroContext c)
    {
        var picked = c.Selected<ComponentOccurrence>();
        if (picked.Count == 0)
        {
            throw new MacroException("Select components first.");
        }

        var extra = c.Text("Folder");
        var opened = new List<string>();
        var missing = new List<string>();
        foreach (var occurrence in picked)
        {
            var path = ((Document)occurrence.Definition.Document).FullFileName;
            var found = DrawingFor(path, extra);
            if (found is null)
            {
                missing.Add(IOPath.GetFileNameWithoutExtension(path));
                continue;
            }

            if (!opened.Contains(found, StringComparer.OrdinalIgnoreCase))
            {
                c.App.Documents.Open(found, true);
                opened.Add(found);
            }
        }

        return $"Opened {opened.Count} drawings." + (missing.Count > 0 ? $"\nNo drawing found for: {string.Join(", ", missing.Distinct())}." : "");
    }

    private static string OpenReferenced(MacroContext c)
    {
        var drawing = c.ActiveAs<DrawingDocument>("a drawing");
        var view = c.Selected<DrawingView>().FirstOrDefault()
            ?? (drawing.ActiveSheet.DrawingViews.Count > 0 ? drawing.ActiveSheet.DrawingViews[1] : null)
            ?? throw new MacroException("The sheet has no view.");
        var path = ((Document)view.ReferencedDocumentDescriptor.ReferencedDocument).FullFileName;
        c.App.Documents.Open(path, true);
        return $"Opened {IOPath.GetFileName(path)}.";
    }
}
