using FastenerStudio.Core.Macros;
using Inventor;
using static FastenerStudio.Cad.Inventor.Macros.InventorMacros;
using File = System.IO.File;

namespace FastenerStudio.Cad.Inventor.Macros;

/// <summary>Macros that clean up a model: parameters, folders, colours, part numbers.</summary>
internal static class ParameterMacros
{
    public static IReadOnlyList<InventorMacro> All { get; } =
    [
        Port("delete-model-equations",
            "Deletes the user parameters of the active part or assembly: Inventor’s counterpart of equations.",
            "Open a part or an assembly and run it. A parameter that something still uses can’t be deleted and is listed. Model parameters (a feature’s own dimensions) stay.",
            [],
            [DeletesThings], DeleteUserParameters),

        Port("delete-empty-folders",
            "Deletes the folders of the browser that hold nothing.",
            "Open a part or an assembly and run it. A folder that holds only empty folders counts as empty.",
            [],
            [DeletesThings], DeleteEmptyFolders),

        Port("delete-feature-folder-all-children",
            "Deletes a browser folder with everything in it.",
            "Open a part or an assembly and run it. Inventor can’t select a folder for a macro, so give its name. Features that others depend on go too, as in Inventor’s own Delete.",
            [
                Text("Folder name", "", "The folder’s name, as in the browser. Required."),
                Flag("Confirm", false, "Tick it to go ahead: the folder can’t be brought back."),
            ],
            [DeletesThings], DeleteFolderWithContents),

        Port("auto-part-number-title",
            "Gives the active document the next part number from a counter kept in a text file: PRT-001, PRT-002...",
            "Open a part or assembly and run it. The number is written to its Part Number iProperty. The file holds the last number used; it is made if it isn’t there.",
            [
                Text("Counter file", "", "The text file that holds the last number. Required."),
                Text("Prefix", "PRT-", "Put before the number."),
                Number("Digits", 3, "The number is padded with zeros to this many digits."),
            ],
            [WritesFiles], NextPartNumber),
    ];

    private static IEnumerable<BrowserNode> Nodes(BrowserNode node)
    {
        foreach (BrowserNode child in node.BrowserNodes)
        {
            yield return child;
            foreach (var below in Nodes(child))
            {
                yield return below;
            }
        }
    }

    private static string DeleteUserParameters(MacroContext c)
    {
        var parameters = c.Active switch
        {
            PartDocument p => p.ComponentDefinition.Parameters,
            AssemblyDocument a => a.ComponentDefinition.Parameters,
            _ => throw new MacroException("Open a part or an assembly first."),
        };

        var names = new List<string>();
        foreach (UserParameter u in parameters.UserParameters)
        {
            names.Add(u.Name);
        }

        var deleted = 0;
        var kept = new List<string>();
        foreach (var name in names)
        {
            try
            {
                parameters.UserParameters[name].Delete();
                deleted++;
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException)
            {
                kept.Add(name);
            }
        }

        return names.Count == 0
            ? "There are no user parameters."
            : $"Deleted {deleted} user parameters." + (kept.Count > 0 ? $"\nStill in use, so kept: {string.Join(", ", kept)}." : "");
    }

    private static bool IsEmptyFolder(BrowserNode node) =>
        node.NativeObject is BrowserFolder && node.BrowserNodes.Cast<BrowserNode>().All(IsEmptyFolder);

    private static string DeleteEmptyFolders(MacroContext c)
    {
        var pane = c.Active switch
        {
            PartDocument or AssemblyDocument => c.Active.BrowserPanes.ActivePane,
            _ => throw new MacroException("Open a part or an assembly first."),
        };

        var empty = Nodes(pane.TopNode).Where(IsEmptyFolder).ToList();
        // A folder inside an empty one goes with it
        var count = 0;
        foreach (var node in empty)
        {
            try
            {
                ((BrowserFolder)node.NativeObject).Delete();
                count++;
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                // already gone with its parent
            }
        }

        return count == 0 ? "No folder is empty." : $"Deleted {count} empty folders.";
    }

    private static string DeleteFolderWithContents(MacroContext c)
    {
        var name = c.Text("Folder name");
        if (name.Length == 0)
        {
            throw new MacroException("Give the folder’s name.");
        }

        if (c.Active is not (PartDocument or AssemblyDocument))
        {
            throw new MacroException("Open a part or an assembly first.");
        }

        var node = Nodes(c.Active.BrowserPanes.ActivePane.TopNode)
            .FirstOrDefault(n => n.NativeObject is BrowserFolder f && string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new MacroException($"There is no folder “{name}”.");
        if (!c.Flag("Confirm"))
        {
            throw new MacroException($"Tick “Confirm” to delete the folder {name} and everything in it.");
        }

        var count = node.BrowserNodes.Count;
        foreach (var child in node.BrowserNodes.Cast<BrowserNode>().ToList())
        {
            try
            {
                ((dynamic)child.NativeObject).Delete();
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
            {
                // taken with something it depends on
            }
        }

        try
        {
            ((BrowserFolder)node.NativeObject).Delete();
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // the folder went when its last item did
        }

        return $"Deleted the folder {name} and its {count} items.";
    }

    private static string NextPartNumber(MacroContext c)
    {
        var path = c.Text("Counter file");
        if (path.Length == 0)
        {
            throw new MacroException("Give the counter file.");
        }

        var digits = (int)c.Number("Digits");
        if (digits is < 1 or > 12)
        {
            throw new MacroException("Digits must be between 1 and 12.");
        }

        var last = 0;
        if (File.Exists(path) && !int.TryParse(File.ReadAllText(path).Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out last))
        {
            throw new MacroException($"{path} doesn’t hold a whole number.");
        }

        var next = last + 1;
        var number = c.Text("Prefix") + next.ToString(new string('0', digits), System.Globalization.CultureInfo.InvariantCulture);
        c.Active.PropertySets["Design Tracking Properties"]["Part Number"].Value = number;
        File.WriteAllText(path, next.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return $"Part number {number}.";
    }
}
