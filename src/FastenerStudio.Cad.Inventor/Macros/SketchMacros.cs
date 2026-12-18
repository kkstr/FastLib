using System.Globalization;
using FastenerStudio.Core.Macros;
using Inventor;
using static FastenerStudio.Cad.Inventor.Macros.InventorMacros;
using File = System.IO.File;
using IOPath = System.IO.Path;

namespace FastenerStudio.Cad.Inventor.Macros;

/// <summary>Sketch macros: points in, arcs selected, sketches out.</summary>
internal static class SketchMacros
{
    public static IReadOnlyList<InventorMacro> All { get; } =
    [
        Port("csv-import-points",
            "Adds the points of a CSV file to the selected sketch.",
            "Select a sketch (in the browser) or edit it, then run it. A 2D sketch takes X and Y in its own plane; a 3D sketch takes X, Y and Z. Lines may be separated by commas, semicolons or tabs.",
            [
                Text("Input file", "", "The CSV file."),
                Choice("Unit", "mm", "The unit of the coordinates.", Units),
                Flag("First line is a header", true, "Skip the first line."),
            ],
            [], ImportPoints),

        Port("select-equal-arcs",
            "Selects every arc and circle of the sketch that has the same radius as the one selected.",
            "Select one arc or circle in a sketch, then run it.",
            [Number("Tolerance", 0.001, "How close the radii must be, in millimetres.")],
            [], SelectEqualArcs),

        Port("export-dxf-dwg",
            "Saves the selected sketch as a DXF or DWG file.",
            "Select a sketch in the browser, or edit it, then run it.",
            [
                Choice("Format", "DXF", "The file format.", "DXF", "DWG"),
                Text("Folder", "", "Where to write it. Empty: beside the document, named after it and the sketch."),
            ],
            [WritesFiles], ExportSketch),
    ];

    private static object ChosenSketch(MacroContext c) =>
        c.Selected<PlanarSketch>().FirstOrDefault() as object
        ?? c.Selected<Sketch3D>().FirstOrDefault() as object
        ?? (c.App.ActiveEditObject is PlanarSketch or Sketch3D ? c.App.ActiveEditObject : null)
        ?? throw new MacroException("Select a sketch first (in the browser), or finish editing it.");

    private static string ImportPoints(MacroContext c)
    {
        var file = c.Text("Input file");
        if (!File.Exists(file))
        {
            throw new MacroException(file.Length == 0 ? "Give the CSV file to read." : $"The file {file} doesn’t exist.");
        }

        var sketch = ChosenSketch(c);
        var unit = c.Text("Unit");
        var lines = File.ReadAllLines(file).Skip(c.Flag("First line is a header") ? 1 : 0).Where(l => l.Trim().Length > 0).ToList();
        var geometry = c.App.TransientGeometry;
        var added = 0;
        foreach (var line in lines)
        {
            var parts = line.Split([',', ';', '\t'], StringSplitOptions.TrimEntries);
            var numbers = parts.Select(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? (double?)n : null).ToList();
            var needed = sketch is Sketch3D ? 3 : 2;
            if (numbers.Count < needed || numbers.Take(needed).Any(n => n is null))
            {
                throw new MacroException($"Line {lines.IndexOf(line) + 1} isn’t {needed} numbers: {line}");
            }

            switch (sketch)
            {
                case PlanarSketch planar:
                    planar.SketchPoints.Add(geometry.CreatePoint2d(ToCm(numbers[0]!.Value, unit), ToCm(numbers[1]!.Value, unit)));
                    break;
                case Sketch3D three:
                    three.SketchPoints3D.Add(geometry.CreatePoint(ToCm(numbers[0]!.Value, unit), ToCm(numbers[1]!.Value, unit), ToCm(numbers[2]!.Value, unit)));
                    break;
            }

            added++;
        }

        return added == 0 ? "The file has no points." : $"Added {added} points.";
    }

    private static string SelectEqualArcs(MacroContext c)
    {
        var tolerance = c.Number("Tolerance") / 10;
        var chosen = c.Selected<SketchArc>().FirstOrDefault() as object ?? c.Selected<SketchCircle>().FirstOrDefault()
            ?? throw new MacroException("Select an arc or a circle first.");
        var (radius, sketch) = chosen switch
        {
            SketchArc a => (a.Radius, (PlanarSketch)a.Parent),
            SketchCircle k => (k.Radius, (PlanarSketch)k.Parent),
            _ => throw new MacroException("Select an arc or a circle first."),
        };

        var document = c.Active;
        var equal = new List<object>();
        foreach (SketchArc a in sketch.SketchArcs)
        {
            if (Math.Abs(a.Radius - radius) <= tolerance)
            {
                equal.Add(a);
            }
        }

        foreach (SketchCircle k in sketch.SketchCircles)
        {
            if (Math.Abs(k.Radius - radius) <= tolerance)
            {
                equal.Add(k);
            }
        }

        document.SelectSet.Clear();
        foreach (var item in equal)
        {
            document.SelectSet.Select(item);
        }

        return $"Selected {equal.Count} arcs and circles of radius {FromCm(radius, "mm"):0.###} mm.";
    }

    private static string ExportSketch(MacroContext c)
    {
        var sketch = ChosenSketch(c);
        var format = c.Text("Format");
        var name = sketch switch
        {
            PlanarSketch p => p.Name,
            Sketch3D s => s.Name,
            _ => "sketch",
        };
        if (sketch is not PlanarSketch planar)
        {
            throw new MacroException("Only a 2D sketch can be saved as DXF or DWG.");
        }

        var file = IOPath.Combine(c.Folder("Folder"), $"{c.ActiveName}-{name}.{format.ToLowerInvariant()}");

        planar.DataIO.WriteDataToFile(format, file);
        return $"Saved {name} to {file}.";
    }
}
