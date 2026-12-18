using System.Diagnostics;
using System.Globalization;
using System.Text;
using FastenerStudio.Core.Macros;
using Inventor;
using static FastenerStudio.Cad.Inventor.Macros.InventorMacros;
using File = System.IO.File;
using IOPath = System.IO.Path;

namespace FastenerStudio.Cad.Inventor.Macros;

/// <summary>Assembly macros.</summary>
internal static class AssemblyMacros
{
    public static IReadOnlyList<InventorMacro> All { get; } =
    [
        Port("count-all-selected-components",
            "Counts the components selected in the active assembly: how many, and how many different ones.",
            "Select components in the graphics window or the browser, then run it.",
            [],
            [], CountSelected),

        Port("copy-path",
            "Lists the file paths of the selected components, one to a line, with a button to copy them.",
            "Select components in the graphics window or the browser, then run it. The paths are shown in the result.",
            [],
            [], ComponentPaths),

        Port("show-selected-assembly-component-window-folder",
            "Opens the folder of the selected component in Windows Explorer, with its file selected.",
            "Select one component, then run it.",
            [],
            [], ShowInFolder),

        Port("export-positions",
            "Writes where every component of the active assembly sits to a CSV file: its file, name and the position of its origin.",
            "Open an assembly and run it. Positions are of each component’s origin in the assembly’s space.",
            [
                Choice("Unit", "mm", "The unit of the coordinates.", Units),
                Flag("Include sub-assembly parts", false, "Also list the parts inside sub-assemblies."),
                Text("Output file", "", "Where to write it. Empty: beside the assembly, named after it."),
            ],
            [WritesFiles], ExportPositions),

        Port("fix-remove-mates",
            "Removes every constraint and joint of the active assembly and grounds its top-level components.",
            "Open an assembly and run it. Each of the two can be switched off.",
            [Flag("Fix components", true, "Ground every top-level component."), Flag("Remove mates", true, "Delete constraints and joints.")],
            [DeletesThings], FixAndRemoveMates),

        Port("set-solving",
            "Makes the selected sub-assemblies flexible or rigid.",
            "Select sub-assemblies in the browser or the graphics window and run it. Parts are left as they are: only a sub-assembly can be flexible.",
            [Flag("Flexible", true, "Untick to make them rigid.")],
            [], SetFlexible),

        Port("write-quantities",
            "Writes how many times each part is used in the active assembly into a custom property of the part.",
            "Open an assembly and run it. Every part used gets the property, with the total over all sub-assemblies. The parts change, so they will ask to be saved.",
            [
                Text("Property", "Qty", "Name of the custom property."),
                Flag("Include reference components", false, "Count components whose BOM structure is Reference."),
            ],
            [], WriteQuantities),

        Port("replace",
            "Replaces the selected components by files of the same name, with a suffix added, from another folder.",
            "Select components and run it. For a component Bolt.ipt, with the suffix _new, it looks for Bolt_new.ipt in the folder given.",
            [
                Text("Folder", "", "Where the replacements are."),
                Text("Suffix", "_new", "Added to the file name."),
                Flag("Replace all instances", false, "Replace every use of the component, not only the selected ones."),
            ],
            [], ReplaceComponents),
    ];

    private static AssemblyDocument Assembly(MacroContext c) => c.ActiveAs<AssemblyDocument>("an assembly");

    private static string FileOf(ComponentOccurrence o) => o.Definition.Document is Document d ? ((Document)d).FullFileName : "";

    private static List<ComponentOccurrence> SelectedComponents(MacroContext c)
    {
        var picked = c.Selected<ComponentOccurrence>();
        return picked.Count > 0 ? picked : throw new MacroException("Select components first.");
    }

    private static string CountSelected(MacroContext c)
    {
        var picked = SelectedComponents(c);
        var distinct = picked.GroupBy(o => FileOf(o).Length > 0 ? FileOf(o) : o.Name, StringComparer.OrdinalIgnoreCase).ToList();
        c.Say($"{picked.Count} selected, {distinct.Count} different:");
        foreach (var g in distinct)
        {
            c.Say($"{g.Count()} × {IOPath.GetFileName(g.Key)}");
        }

        return c.Report("");
    }

    private static string ComponentPaths(MacroContext c)
    {
        var paths = SelectedComponents(c).Select(FileOf).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return paths.Count == 0 ? "The selected components have no file yet." : string.Join('\n', paths);
    }

    private static string ShowInFolder(MacroContext c)
    {
        var path = FileOf(SelectedComponents(c)[0]);
        if (!File.Exists(path))
        {
            throw new MacroException("The component has no file on disk.");
        }

        using var _ = Process.Start(new ProcessStartInfo("explorer.exe") { Arguments = $"/select,\"{path}\"", UseShellExecute = false });
        return $"Showed {IOPath.GetFileName(path)} in its folder.";
    }

    private static IEnumerable<(ComponentOccurrence Occurrence, string Path)> Leaves(System.Collections.IEnumerable list, bool deep, string parent = "")
    {
        foreach (ComponentOccurrence o in list)
        {
            var path = parent.Length == 0 ? o.Name : $"{parent}/{o.Name}";
            yield return (o, path);
            if (deep && o.DefinitionDocumentType == DocumentTypeEnum.kAssemblyDocumentObject)
            {
                foreach (var inner in Leaves(o.SubOccurrences, deep, path))
                {
                    yield return inner;
                }
            }
        }
    }

    private static string ExportPositions(MacroContext c)
    {
        var assembly = Assembly(c);
        var unit = c.Text("Unit");
        var deep = c.Flag("Include sub-assembly parts");
        var rows = new List<string> { $"File,Name,X ({unit}),Y ({unit}),Z ({unit})" };
        foreach (var (o, path) in Leaves(assembly.ComponentDefinition.Occurrences, deep))
        {
            var move = o.Transformation.Translation;
            string N(double cm) => FromCm(cm, unit).ToString("0.######", CultureInfo.InvariantCulture);
            rows.Add(string.Join(',', Csv(FileOf(o)), Csv(path), N(move.X), N(move.Y), N(move.Z)));
        }

        if (rows.Count == 1)
        {
            throw new MacroException("The assembly has no components.");
        }

        var given = c.Text("Output file");
        var file = given.Length > 0 ? given : IOPath.Combine(c.Folder(""), c.ActiveName + "-positions.csv");
        if (!Directory.Exists(IOPath.GetDirectoryName(IOPath.GetFullPath(file))))
        {
            throw new MacroException($"The folder for {file} doesn’t exist.");
        }

        File.WriteAllLines(file, rows, Encoding.UTF8);
        return $"Wrote the positions of {rows.Count - 1} components to {file}.";
    }

    private static string FixAndRemoveMates(MacroContext c)
    {
        var definition = Assembly(c).ComponentDefinition;
        if (c.Flag("Remove mates"))
        {
            var constraints = definition.Constraints.Count;
            for (var i = constraints; i >= 1; i--)
            {
                definition.Constraints[i].Delete();
            }

            var joints = definition.Joints.Count;
            for (var i = joints; i >= 1; i--)
            {
                definition.Joints[i].Delete();
            }

            c.Say($"Removed {constraints} constraints and {joints} joints.");
        }

        if (c.Flag("Fix components"))
        {
            var grounded = 0;
            foreach (ComponentOccurrence o in definition.Occurrences)
            {
                if (!o.Grounded)
                {
                    o.Grounded = true;
                    grounded++;
                }
            }

            c.Say($"Grounded {grounded} components.");
        }

        return c.Report("Nothing was asked for.");
    }

    private static string SetFlexible(MacroContext c)
    {
        var flexible = c.Flag("Flexible");
        var changed = 0;
        foreach (var o in SelectedComponents(c).Where(o => o.DefinitionDocumentType == DocumentTypeEnum.kAssemblyDocumentObject))
        {
            o.Flexible = flexible;
            changed++;
        }

        return changed == 0
            ? "None of the selected components is a sub-assembly."
            : $"Made {changed} sub-assemblies {(flexible ? "flexible" : "rigid")}.";
    }

    private static string WriteQuantities(MacroContext c)
    {
        var assembly = Assembly(c);
        var name = c.Text("Property");
        if (name.Length == 0)
        {
            throw new MacroException("Give the property a name.");
        }

        var includeReference = c.Flag("Include reference components");
        var counts = new Dictionary<string, (Document Document, int Count)>(StringComparer.OrdinalIgnoreCase);
        foreach (ComponentOccurrence o in assembly.ComponentDefinition.Occurrences.AllLeafOccurrences)
        {
            if (o.Suppressed || (!includeReference && o.BOMStructure == BOMStructureEnum.kReferenceBOMStructure))
            {
                continue;
            }

            var document = (Document)o.Definition.Document;
            counts[document.FullFileName] = counts.TryGetValue(document.FullFileName, out var seen) ? (seen.Document, seen.Count + 1) : (document, 1);
        }

        if (counts.Count == 0)
        {
            throw new MacroException("The assembly has no parts to count.");
        }

        foreach (var (document, count) in counts.Values)
        {
            var set = document.PropertySets["Inventor User Defined Properties"];
            Property? held = null;
            foreach (Property p in set)
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    held = p;
                }
            }

            if (held is null)
            {
                set.Add(count, name);
            }
            else
            {
                held.Value = count;
            }
        }

        return $"Wrote {name} to {counts.Count} parts ({counts.Values.Sum(v => v.Count)} uses in all).";
    }

    private static string ReplaceComponents(MacroContext c)
    {
        var folder = c.Text("Folder");
        if (!Directory.Exists(folder))
        {
            throw new MacroException(folder.Length == 0 ? "Give the folder the replacements are in." : $"The folder {folder} doesn’t exist.");
        }

        var all = c.Flag("Replace all instances");
        var done = 0;
        var missing = new List<string>();
        foreach (var o in SelectedComponents(c))
        {
            var original = FileOf(o);
            var replacement = IOPath.Combine(folder, IOPath.GetFileNameWithoutExtension(original) + c.Text("Suffix") + IOPath.GetExtension(original));
            if (!File.Exists(replacement))
            {
                missing.Add(IOPath.GetFileName(replacement));
                continue;
            }

            o.Replace(replacement, all);
            done++;
        }

        if (missing.Count > 0)
        {
            c.Say($"Not found in the folder: {string.Join(", ", missing)}.");
        }

        return $"Replaced {done} components.\n{c.Report("")}".TrimEnd();
    }
}
