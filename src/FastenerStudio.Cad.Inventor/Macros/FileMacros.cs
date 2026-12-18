using System.Globalization;
using System.Text;
using FastenerStudio.Core.Macros;
using Inventor;
using static FastenerStudio.Cad.Inventor.Macros.InventorMacros;
using File = System.IO.File;
using IOPath = System.IO.Path;

namespace FastenerStudio.Cad.Inventor.Macros;

/// <summary>Macros about files and documents: saving, closing, exporting, importing, collecting.</summary>
internal static class FileMacros
{
    public const string PdfAddIn = "{0AC6FD96-2F4D-42CE-8BE0-8AEA580399E4}";

    /// <summary>The formats, by the Inventor translator that writes them.</summary>
    private static readonly (string Name, string AddIn, string Extension, DocumentTypeEnum[] For)[] Formats =
    [
        ("STEP", "{90AF7F40-0C01-11D5-8E83-0010B541CD80}", ".stp", [DocumentTypeEnum.kPartDocumentObject, DocumentTypeEnum.kAssemblyDocumentObject]),
        ("IGES", "{90AF7F44-0C01-11D5-8E83-0010B541CD80}", ".igs", [DocumentTypeEnum.kPartDocumentObject, DocumentTypeEnum.kAssemblyDocumentObject]),
        ("SAT", "{89162634-02B6-11D5-8E80-0010B541CD80}", ".sat", [DocumentTypeEnum.kPartDocumentObject, DocumentTypeEnum.kAssemblyDocumentObject]),
        ("STL", "{533E9A98-FC3B-11D4-8E7E-0010B541CD80}", ".stl", [DocumentTypeEnum.kPartDocumentObject, DocumentTypeEnum.kAssemblyDocumentObject]),
        ("DWG", "{C24E3AC2-122E-11D5-8E91-0010B541CD80}", ".dwg", [DocumentTypeEnum.kDrawingDocumentObject]),
        ("DXF", "{C24E3AC4-122E-11D5-8E91-0010B541CD80}", ".dxf", [DocumentTypeEnum.kDrawingDocumentObject]),
        ("PDF", PdfAddIn, ".pdf", [DocumentTypeEnum.kDrawingDocumentObject]),
    ];

    public static IReadOnlyList<InventorMacro> All { get; } =
    [
        Port("close-all-documents-except-active",
            "Closes every open document except the one in front.",
            "Run it with the document you want to keep in front. A document with unsaved changes is left open, unless you choose to discard them.",
            [Flag("Discard unsaved changes", false, "Close documents with unsaved changes too, losing them.")],
            [ClosesDocuments], CloseOthers),

        Port("save-all-silently",
            "Saves every open document that has changed, without asking.",
            "Run it. A document that has never been saved has no file name to save to, so it is skipped and listed.",
            [],
            [WritesFiles], SaveAll),

        Port("export-multi-formats",
            "Exports the active document to several formats in one go.",
            "Open a part or assembly (STEP, IGES, SAT, STL) or a drawing (DWG, DXF, PDF), tick the formats and run it. Files are named after the document.",
            [
                Flag("STEP file", true, "Part or assembly."),
                Flag("IGES file", false, "Part or assembly."),
                Flag("SAT file", false, "Part or assembly."),
                Flag("STL file", false, "Part or assembly."),
                Flag("DWG file", true, "Drawing."),
                Flag("DXF file", false, "Drawing."),
                Flag("PDF file", true, "Drawing: all sheets in one file."),
                Text("Folder", "", "Where to write them. Empty: beside the document, or in Documents if it isn’t saved."),
            ],
            [WritesFiles], ExportMany),

        Port("import-step",
            "Opens every STEP file of a folder and saves each as an Inventor file, in a sub-folder of its name.",
            "Give the folder with the STEP files and the folder to save into, then run it. Each file becomes a part, or an assembly if it holds several bodies.",
            [
                Text("Folder", "", "The folder with the STEP files."),
                Text("Destination", "", "Where to save. Empty: the same folder."),
                Flag("Overwrite", false, "Replace files that are already there."),
            ],
            [WritesFiles], ImportStep),

        Port("collect-reference-documents",
            "Copies files of chosen types (DXF, PDF...) from a folder and its sub-folders into one folder.",
            "Give the folder to search and the folder to collect into, then run it.",
            [
                Text("Search folder", "", "Empty: the folder of the active document."),
                Text("Extensions", "dxf,pdf", "File types, separated by commas."),
                Flag("Search sub-folders", false, "Look inside the folders below as well."),
                Text("Collect into", "", "Empty: a folder named Collected inside the search folder."),
                Flag("Overwrite", false, "Replace a file of the same name."),
            ],
            [WritesFiles], CollectFiles),

        Port("export-table-csv",
            "Writes the bill of materials of the active assembly, or the parts lists of the active drawing, to CSV files.",
            "Open an assembly or a drawing and run it. An assembly gives its structured bill of materials: item, part number, description, quantity and file.",
            [
                Text("Output file", "", "Where to write it. Empty: beside the document, named after it. A drawing with several parts lists adds a number."),
                Flag("Header row", true, "Start with the column names."),
            ],
            [WritesFiles], ExportTable),
    ];

    /// <summary>Saves a copy of a document with one of Inventor's translators.</summary>
    public static void SaveCopy(MacroContext c, string addInId, Document document, string path, Action<NameValueMap>? options = null)
    {
        var addIn = c.App.ApplicationAddIns.ItemById[addInId] as TranslatorAddIn
            ?? throw new MacroException("Inventor doesn’t have the translator for this format.");
        addIn.Activate();
        var context = c.App.TransientObjects.CreateTranslationContext();
        context.Type = IOMechanismEnum.kFileBrowseIOMechanism;
        var map = c.App.TransientObjects.CreateNameValueMap();
        if (addIn.HasSaveCopyAsOptions[document, context, map])
        {
            options?.Invoke(map);
        }

        var target = c.App.TransientObjects.CreateDataMedium();
        target.FileName = path;
        addIn.SaveCopyAs(document, context, map, target);
    }

    private static string CloseOthers(MacroContext c)
    {
        var keep = c.Active.InternalName;
        var discard = c.Flag("Discard unsaved changes");
        var closed = 0;
        var kept = new List<string>();
        foreach (Document d in c.App.Documents.VisibleDocuments.Cast<Document>().ToList())
        {
            if (d.InternalName == keep)
            {
                continue;
            }

            if (d.Dirty && !discard)
            {
                kept.Add(d.DisplayName);
                continue;
            }

            d.Close(true);
            closed++;
        }

        return kept.Count == 0 ? $"Closed {closed} documents." : $"Closed {closed} documents. Left open, with unsaved changes: {string.Join(", ", kept)}.";
    }

    private static string SaveAll(MacroContext c)
    {
        var saved = 0;
        var skipped = new List<string>();
        foreach (Document d in c.App.Documents.VisibleDocuments.Cast<Document>().ToList())
        {
            if (!d.Dirty)
            {
                continue;
            }

            if (!IOPath.IsPathRooted(d.FullFileName) || !File.Exists(d.FullFileName))
            {
                skipped.Add(d.DisplayName);
                continue;
            }

            d.Save2(false);
            saved++;
        }

        return skipped.Count == 0
            ? $"Saved {saved} documents."
            : $"Saved {saved} documents. Not saved, as they have no file yet: {string.Join(", ", skipped)}.";
    }

    private static string ExportMany(MacroContext c)
    {
        var document = c.Active;
        var folder = c.Folder("Folder");
        var made = new List<string>();
        var skipped = new List<string>();
        foreach (var (name, addIn, extension, kinds) in Formats)
        {
            if (!c.Flag(name + " file"))
            {
                continue;
            }

            if (!kinds.Contains(document.DocumentType))
            {
                skipped.Add(name);
                continue;
            }

            var file = IOPath.Combine(folder, c.ActiveName + extension);
            if (extension is ".dwg" or ".dxf")
            {
                // Inventor's AutoCAD translators won't run without a settings file; a saved copy uses the ones in force
                document.SaveAs(file, true);
            }
            else
            {
                SaveCopy(c, addIn, document, file);
            }

            made.Add(file);
        }

        if (made.Count == 0)
        {
            throw new MacroException(skipped.Count > 0
                ? $"{string.Join(", ", skipped)} can’t be made from this kind of document."
                : "Tick at least one format.");
        }

        var note = skipped.Count > 0 ? $"\nNot made, wrong kind of document: {string.Join(", ", skipped)}." : "";
        return $"Wrote {made.Count} file{(made.Count == 1 ? "" : "s")} to {folder}:\n{string.Join('\n', made.Select(IOPath.GetFileName))}{note}";
    }

    private static string ImportStep(MacroContext c)
    {
        var from = c.Text("Folder");
        if (!Directory.Exists(from))
        {
            throw new MacroException(from.Length == 0 ? "Give the folder with the STEP files." : $"The folder {from} doesn’t exist.");
        }

        var into = c.Text("Destination").Length > 0 ? c.Text("Destination") : from;
        Directory.CreateDirectory(into);
        var files = Directory.EnumerateFiles(from).Where(f => IOPath.GetExtension(f).ToLowerInvariant() is ".stp" or ".step" or ".ste").Order().ToList();
        if (files.Count == 0)
        {
            throw new MacroException("There are no STEP files in that folder.");
        }

        var done = 0;
        var kept = new List<string>();
        var failed = new List<string>();
        foreach (var file in files)
        {
            var name = IOPath.GetFileNameWithoutExtension(file);
            var folder = IOPath.Combine(into, name);
            var imported = c.App.Documents.Open(file, false);
            var id = imported.InternalName;
            try
            {
                var target = IOPath.Combine(folder, name + (imported.DocumentType == DocumentTypeEnum.kAssemblyDocumentObject ? ".iam" : ".ipt"));
                if (File.Exists(target) && !c.Flag("Overwrite"))
                {
                    kept.Add(name);
                    continue;
                }

                Directory.CreateDirectory(folder);
                imported.SaveAs(target, true); // a copy: the imported document stays unsaved, and closes without asking
                done++;
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                failed.Add(name);
            }
            finally
            {
                // Closing the document that was opened can leave it open; the one found again goes
                imported.Close(true);
                foreach (Document open in c.App.Documents.Cast<Document>().ToList())
                {
                    if (open.InternalName == id)
                    {
                        open.Close(true);
                    }
                }
            }
        }

        return $"Saved {done} of {files.Count} STEP files into {into}."
            + (kept.Count > 0 ? $"\nAlready there, so left: {string.Join(", ", kept)}." : "")
            + (failed.Count > 0 ? $"\nCouldn’t save: {string.Join(", ", failed)}." : "");
    }

    private static string CollectFiles(MacroContext c)
    {
        var search = c.Text("Search folder").Length > 0 ? c.Text("Search folder") : c.Folder("Search folder");
        if (!Directory.Exists(search))
        {
            throw new MacroException($"The folder {search} doesn’t exist.");
        }

        var wanted = c.Text("Extensions").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(e => "." + e.TrimStart('.').ToLowerInvariant()).ToHashSet();
        if (wanted.Count == 0)
        {
            throw new MacroException("Give at least one extension.");
        }

        var into = c.Text("Collect into").Length > 0 ? c.Text("Collect into") : IOPath.Combine(search, "Collected");
        var option = c.Flag("Search sub-folders") ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        var copied = 0;
        var skipped = new List<string>();
        foreach (var file in Directory.EnumerateFiles(search, "*", option))
        {
            if (!wanted.Contains(IOPath.GetExtension(file).ToLowerInvariant())
                || string.Equals(IOPath.GetDirectoryName(file), into, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Directory.CreateDirectory(into);
            var target = IOPath.Combine(into, IOPath.GetFileName(file));
            if (File.Exists(target) && !c.Flag("Overwrite"))
            {
                skipped.Add(IOPath.GetFileName(file));
                continue;
            }

            File.Copy(file, target, overwrite: true);
            copied++;
        }

        return $"Copied {copied} files into {into}."
            + (skipped.Count > 0 ? $"\nLeft, as a file of that name is already there: {string.Join(", ", skipped.Distinct())}." : "");
    }

    private static string ExportTable(MacroContext c)
    {
        var document = c.Active;
        var tables = new List<List<string[]>>();
        switch (document)
        {
            case AssemblyDocument assembly:
                var bom = assembly.ComponentDefinition.BOM;
                bom.StructuredViewEnabled = true;
                var rows = new List<string[]>();
                AddRows(bom.BOMViews["Structured"].BOMRows, rows);
                tables.Add([["Item", "Part Number", "Description", "Quantity", "File"], .. rows]);
                break;
            case DrawingDocument drawing:
                foreach (Sheet sheet in drawing.Sheets)
                {
                    foreach (PartsList list in sheet.PartsLists)
                    {
                        var table = new List<string[]>();
                        var columns = list.PartsListColumns.Count;
                        table.Add([.. Enumerable.Range(1, columns).Select(i => list.PartsListColumns[i].Title)]);
                        for (var r = 1; r <= list.PartsListRows.Count; r++)
                        {
                            table.Add([.. Enumerable.Range(1, columns).Select(i => list.PartsListRows[r][i].Value)]);
                        }

                        tables.Add(table);
                    }
                }

                break;
            default:
                throw new MacroException("Open an assembly or a drawing first.");
        }

        if (tables.Count == 0)
        {
            throw new MacroException("There is no bill of materials or parts list to export.");
        }

        var given = c.Text("Output file");
        var made = new List<string>();
        for (var i = 0; i < tables.Count; i++)
        {
            var file = given.Length > 0 ? given : IOPath.Combine(c.Folder(""), c.ActiveName + "-bom.csv");
            if (tables.Count > 1)
            {
                file = IOPath.Combine(IOPath.GetDirectoryName(file)!, $"{IOPath.GetFileNameWithoutExtension(file)}-{i + 1}{IOPath.GetExtension(file)}");
            }

            if (!Directory.Exists(IOPath.GetDirectoryName(IOPath.GetFullPath(file))))
            {
                throw new MacroException($"The folder for {file} doesn’t exist.");
            }

            var lines = tables[i].Skip(c.Flag("Header row") ? 0 : 1).Select(r => string.Join(',', r.Select(Csv)));
            File.WriteAllLines(file, lines, Encoding.UTF8);
            made.Add(file);
        }

        return $"Wrote {made.Count} file{(made.Count == 1 ? "" : "s")}:\n{string.Join('\n', made)}";
    }

    private static void AddRows(BOMRowsEnumerator rows, List<string[]> into)
    {
        foreach (BOMRow row in rows)
        {
            var definition = row.ComponentDefinitions[1];
            var document = (Document)definition.Document;
            string Property(string set, string name) => document.PropertySets[set][name].Value?.ToString() ?? "";
            into.Add([
                row.ItemNumber,
                Property("Design Tracking Properties", "Part Number"),
                Property("Design Tracking Properties", "Description"),
                row.TotalQuantity.ToString(CultureInfo.InvariantCulture),
                document.FullFileName,
            ]);
            if (row.ChildRows is { } children)
            {
                AddRows(children, into);
            }
        }
    }
}
