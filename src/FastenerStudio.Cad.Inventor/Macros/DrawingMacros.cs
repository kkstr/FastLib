using System.Text;
using System.Text.RegularExpressions;
using FastenerStudio.Core.Macros;
using Inventor;
using static FastenerStudio.Cad.Inventor.Macros.InventorMacros;
using File = System.IO.File;
using IOPath = System.IO.Path;

namespace FastenerStudio.Cad.Inventor.Macros;

/// <summary>Drawing macros.</summary>
internal static class DrawingMacros
{
    public static IReadOnlyList<InventorMacro> All { get; } =
    [
        Port("export-sheets-pdf",
            "Saves each sheet of the active drawing as its own PDF file.",
            "Open a drawing and run it. Files are named after the drawing and the sheet.",
            [
                Flag("Include drawing name", true, "Start each file name with the drawing’s name."),
                Text("Folder", "", "Where to write them. Empty: beside the drawing, or in Documents if it isn’t saved."),
            ],
            [WritesFiles], ExportSheetsToPdf),

        Port("rename-sheets-custom-properties-values",
            "Renames each sheet of the active drawing after a property of the model its first view shows.",
            "Open a drawing and run it. The property is looked for among the model’s iProperties, custom ones included: Part Number, Description, or one of your own. A sheet with no view, or whose model has no such property, keeps its name.",
            [Text("Property", "Part Number", "The iProperty to name sheets after.")],
            [], RenameSheets),

        Port("print-to-file",
            "Writes the text of every note of the active drawing to a text file.",
            "Open a drawing and run it.",
            [
                Text("Output file", "", "Where to write it. Empty: beside the drawing, named after it."),
                Flag("Include sheet name", true, "Put each sheet’s name above its notes."),
                Text("Only notes containing", "", "Leave empty to write every note."),
            ],
            [WritesFiles], PrintNotes),

        Port("find-delete",
            "Finds notes on the sheets of the active drawing by their text and deletes them.",
            "Open a drawing and run it. With the match “Empty”, every note with no text is deleted and the text box is ignored.",
            [
                Choice("Match", "Empty", "How the notes are found.", "Empty", "Contains", "Equals", "Regular expression"),
                Text("Text", "", "What to look for."),
                Flag("All sheets", true, "Untick to look only on the active sheet."),
            ],
            [DeletesThings], FindAndDeleteNotes),

        Port("increment-revision",
            "Raises the number in the notes that match a pattern: REV 2 becomes REV 3.",
            "Open a drawing and run it. The pattern is a regular expression whose first group holds the number. The note keeps its formatting.",
            [
                Text("Pattern", @"REV\s*(\d+)", "A regular expression; its first group is the number."),
                Number("Step", 1, "Added to the number."),
                Flag("All sheets", true, "Untick to change only the active sheet."),
            ],
            [], IncrementNotes),
    ];

    private static Regex Expression(string pattern, RegexOptions options)
    {
        try
        {
            return new Regex(pattern, options, TimeSpan.FromSeconds(2));
        }
        catch (ArgumentException)
        {
            throw new MacroException($"“{pattern}” isn’t a valid regular expression.");
        }
    }

    private static DrawingDocument Drawing(MacroContext c) => c.ActiveAs<DrawingDocument>("a drawing");

    private static string Safe(string name) => string.Concat(name.Select(ch => IOPath.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));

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

    private static string ExportSheetsToPdf(MacroContext c)
    {
        var drawing = Drawing(c);
        var folder = c.Folder("Folder");
        var prefix = c.Flag("Include drawing name") ? c.ActiveName + "-" : "";
        var done = new List<string>();
        var count = drawing.Sheets.Count;
        for (var n = 1; n <= count; n++)
        {
            var file = IOPath.Combine(folder, Safe(prefix + drawing.Sheets[n].Name) + ".pdf");
            FileMacros.SaveCopy(c, FileMacros.PdfAddIn, c.Active, file, options =>
            {
                options.Value["Sheet_Range"] = (int)PrintRangeEnum.kPrintSheetRange;
                options.Value["Custom_Begin_Sheet"] = n;
                options.Value["Custom_End_Sheet"] = n;
            });
            done.Add(file);
        }

        return $"Saved {done.Count} PDF files to {folder}.";
    }

    /// <summary>A property of a document, wherever it sits among its iProperties.</summary>
    private static string? PropertyOf(Document document, string name)
    {
        foreach (PropertySet set in document.PropertySets)
        {
            foreach (Property p in set)
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && ((object?)p.Value)?.ToString() is { Length: > 0 } text)
                {
                    return text;
                }
            }
        }

        return null;
    }

    private static string RenameSheets(MacroContext c)
    {
        var drawing = Drawing(c);
        var property = c.Text("Property");
        var renamed = 0;
        var left = new List<string>();
        foreach (Sheet sheet in drawing.Sheets)
        {
            var before = sheet.Name;
            if (sheet.DrawingViews.Count == 0
                || sheet.DrawingViews[1].ReferencedDocumentDescriptor.ReferencedDocument is not Document model
                || PropertyOf(model, property) is not { } value)
            {
                left.Add(before);
                continue;
            }

            try
            {
                sheet.Name = value;
                renamed++;
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                left.Add(before); // another sheet has that name
            }
        }

        return left.Count == 0 ? $"Renamed {renamed} sheets." : $"Renamed {renamed} sheets. Kept the names of: {string.Join(", ", left)}.";
    }

    private static IEnumerable<(Sheet Sheet, GeneralNote Note)> Notes(DrawingDocument drawing, bool all)
    {
        foreach (var sheet in SheetsToUse(drawing, all))
        {
            foreach (GeneralNote note in sheet.DrawingNotes.GeneralNotes)
            {
                yield return (sheet, note);
            }
        }
    }

    private static string PrintNotes(MacroContext c)
    {
        var drawing = Drawing(c);
        var filter = c.Text("Only notes containing");
        var lines = new List<string>();
        string? current = null;
        var count = 0;
        foreach (var (sheet, note) in Notes(drawing, all: true))
        {
            var text = note.Text;
            if (filter.Length > 0 && !text.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (c.Flag("Include sheet name") && current != sheet.Name)
            {
                current = sheet.Name;
                lines.Add($"[{sheet.Name}]");
            }

            lines.Add(text);
            count++;
        }

        if (count == 0)
        {
            return "No notes to write.";
        }

        var given = c.Text("Output file");
        var file = given.Length > 0 ? given : IOPath.Combine(c.Folder(""), c.ActiveName + "-notes.txt");
        if (!Directory.Exists(IOPath.GetDirectoryName(IOPath.GetFullPath(file))))
        {
            throw new MacroException($"The folder for {file} doesn’t exist.");
        }

        File.WriteAllLines(file, lines, Encoding.UTF8);
        return $"Wrote {count} notes to {file}.";
    }

    private static string FindAndDeleteNotes(MacroContext c)
    {
        var drawing = Drawing(c);
        var how = c.Text("Match");
        var text = c.Text("Text");
        if (how != "Empty" && text.Length == 0)
        {
            throw new MacroException("Say what to look for.");
        }

        var pattern = how == "Regular expression" ? Expression(text, RegexOptions.None) : null;
        bool Matches(string note) => how switch
        {
            "Empty" => note.Trim().Length == 0,
            "Contains" => note.Contains(text, StringComparison.OrdinalIgnoreCase),
            "Equals" => string.Equals(note.Trim(), text, StringComparison.OrdinalIgnoreCase),
            _ => pattern!.IsMatch(note),
        };

        var found = Notes(drawing, c.Flag("All sheets")).Where(n => Matches(n.Note.Text)).Select(n => n.Note).ToList();
        foreach (var note in found)
        {
            note.Delete();
        }

        return found.Count == 0 ? "No note matched." : $"Deleted {found.Count} notes.";
    }

    private static string IncrementNotes(MacroContext c)
    {
        var drawing = Drawing(c);
        var pattern = Expression(c.Text("Pattern"), RegexOptions.IgnoreCase);
        var step = (long)c.Number("Step");
        var changed = 0;
        foreach (var (_, note) in Notes(drawing, c.Flag("All sheets")).ToList())
        {
            // The text is edited between the tags of the note's formatting, so the formatting stays
            var marked = note.FormattedText;
            var made = false;
            var next = Regex.Replace(marked, "(<[^>]*>)|([^<]+)", part =>
            {
                if (part.Groups[2].Success is false)
                {
                    return part.Value;
                }

                return pattern.Replace(part.Value, m =>
                {
                    var digits = m.Groups[1];
                    if (!digits.Success || !long.TryParse(digits.Value, out var n))
                    {
                        return m.Value;
                    }

                    made = true;
                    var raised = (n + step).ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(digits.Value.Length, '0');
                    return m.Value[..(digits.Index - m.Index)] + raised + m.Value[(digits.Index - m.Index + digits.Length)..];
                });
            });
            if (made)
            {
                note.FormattedText = next;
                changed++;
            }
        }

        return changed == 0 ? "No note matched the pattern." : $"Raised the number in {changed} notes.";
    }
}
