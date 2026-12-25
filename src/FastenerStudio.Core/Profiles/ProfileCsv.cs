using System.Globalization;
using System.Text;

namespace FastenerStudio.Core.Profiles;

/// <summary>What loading a CSV of the owner's own profile sizes did.</summary>
public sealed record ProfileCsvReport(int Added, int Changed, int NewTypes, int Skipped, string? FirstProblem)
{
    public static ProfileCsvReport None { get; } = new(0, 0, 0, 0, null);

    /// <summary>The macro's wording: "CSV: 3 sizes added, 1 changed, 1 new types, 2 lines skipped (line 9: ...)".</summary>
    public string Summary
    {
        get
        {
            var text = new StringBuilder($"CSV: {Added} sizes added");
            if (Changed > 0)
            {
                text.Append(CultureInfo.InvariantCulture, $", {Changed} changed");
            }

            if (NewTypes > 0)
            {
                text.Append(CultureInfo.InvariantCulture, $", {NewTypes} new types");
            }

            if (Skipped > 0)
            {
                text.Append(CultureInfo.InvariantCulture, $", {Skipped} lines skipped ({FirstProblem})");
            }

            return text.ToString();
        }
    }
}

/// <summary>
/// The owner's own sizes and types as a CSV, the macro's format. Lines starting with ' or // are comments; fields are
/// separated by commas, or by semicolons if the line has any outside quotes (then a comma in a number is the decimal
/// point); double quotes protect a delimiter.
/// <c>#TYPE,key,region,label,folder,standard,grade,shape,unit,prefix</c> defines a type (an existing key adds to that
/// type instead); <c>key,size label,file name,value1,value2,...</c> is one size, values in the shape's order and the
/// type's unit. A blank file name uses the label, and <see cref="ProfileNames"/> adds the type and the standard to it; a label already there is replaced.
/// </summary>
public static class ProfileCsv
{
    /// <summary>More than this is not a list of sizes.</summary>
    public const int MaxLines = 50_000;

    public const int MaxLabel = 100;

    private static readonly string[] Shapes =
    [
        "CHS", "RHS", "I", "IT", "C", "T", "L", "LCF", "CCF", "LC", "LZ", "STRUT", "STRUT2",
        "TSLOT", "FLAT", "RBAR", "SBAR", "TIMBER", "DUCTC", "DUCTR", "DUCTO",
    ];

    private sealed class Working(ProfileType header, List<ProfileSize> sizes)
    {
        public ProfileType Header { get; } = header;

        public List<ProfileSize> Sizes { get; } = sizes;
    }

    /// <summary>The catalogue with the CSV's types and sizes put in, and what that did.</summary>
    public static (IReadOnlyList<ProfileType> Types, ProfileCsvReport Report) Apply(string text, IReadOnlyList<ProfileType> catalogue)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(catalogue);
        var types = catalogue.Select(t => new Working(t, [.. t.Sizes])).ToList();
        int added = 0, changed = 0, created = 0, skipped = 0;
        string? first = null;

        void Bad(int line, string why)
        {
            skipped++;
            first ??= $"line {line}: {why}";
        }

        if (text.Length > 0 && text[0] == '﻿')
        {
            text = text[1..];
        }

        var lines = text.ReplaceLineEndings("\n").Split('\n');
        if (lines.Length > MaxLines)
        {
            return (catalogue, new ProfileCsvReport(0, 0, 0, 1, $"more than {MaxLines} lines"));
        }

        for (var n = 0; n < lines.Length; n++)
        {
            var line = n + 1;
            var raw = lines[n].Trim();
            if (raw.Length == 0 || raw[0] == '\'' || raw.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            var semicolons = DelimiterIsSemicolon(raw);
            var f = Split(raw, semicolons ? ';' : ',');
            if (string.Equals(f[0], "#TYPE", StringComparison.OrdinalIgnoreCase))
            {
                if (f.Count < 9)
                {
                    Bad(line, "a #TYPE line needs key, region, label, folder, standard, grade, shape, unit");
                }
                else if (types.Exists(t => string.Equals(t.Header.Key, f[1], StringComparison.OrdinalIgnoreCase)))
                {
                    // An existing key: the rows after it add to that type
                }
                else if (ProfileShapes.Keys(f[7]).Count == 0)
                {
                    Bad(line, $"unknown shape '{f[7]}'");
                }
                else if (f[8] is not ("mm" or "in"))
                {
                    Bad(line, "unit must be mm or in");
                }
                else if (f[1].Length == 0 || f[2].Length == 0 || f[4].Length == 0)
                {
                    Bad(line, "key, region and folder can't be blank");
                }
                else
                {
                    types.Add(new Working(new ProfileType(f[1], f[2], f[3], f[4], f[5], f[6], f[7], f[8], f.Count > 9 ? f[9] : "", []), []));
                    created++;
                }

                continue;
            }

            var target = types.Find(t => string.Equals(t.Header.Key, f[0], StringComparison.OrdinalIgnoreCase));
            if (target is null)
            {
                Bad(line, $"type '{f[0]}' isn't defined (add a #TYPE line first)");
                continue;
            }

            var keys = ProfileShapes.Keys(target.Header.Shape);
            var need = keys.Count - (keys[^1] == "ins" ? 1 : 0); // insulation is optional
            if (f.Count - 3 < need)
            {
                Bad(line, $"needs {need} values ({string.Join(' ', keys)})");
                continue;
            }

            var label = f[1];
            if (label.Length == 0 || label.Length > MaxLabel)
            {
                Bad(line, label.Length == 0 ? "size label is blank" : "size label is too long");
                continue;
            }

            var file = ProfileEvaluator.SafeName(f[2]);
            if (file.Length == 0)
            {
                file = ProfileEvaluator.SafeName(label);
            }

            var values = new double[Math.Min(keys.Count, f.Count - 3)]; // an optional value left out stays out (read as 0)
            var ok = true;
            for (var k = 0; k < values.Length && ok; k++)
            {
                var v = f[k + 3].Trim();
                if (semicolons)
                {
                    v = v.Replace(',', '.');
                }

                ok = double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out values[k]) && double.IsFinite(values[k]);
            }

            if (!ok)
            {
                Bad(line, "a value isn't a number");
                continue;
            }

            var size = new ProfileSize(label, file, values);
            var at = target.Sizes.FindIndex(s => s.Label == label);
            if (at < 0)
            {
                target.Sizes.Add(size);
                added++;
            }
            else
            {
                target.Sizes[at] = size;
                changed++;
            }
        }

        var merged = types.Select(t => t.Header with { Sizes = t.Sizes }).ToList();
        return (merged, new ProfileCsvReport(added, changed, created, skipped, first));
    }

    /// <summary>The whole catalogue as a CSV to edit and load again.</summary>
    public static string Export(IReadOnlyList<ProfileType> catalogue)
    {
        ArgumentNullException.ThrowIfNull(catalogue);
        var text = new StringBuilder();
        text.Append("' FastLib weldment profile catalogue. Load it (or a copy) with Import CSV:\r\n");
        text.Append("' rows with an existing type key and size label replace that size, new labels add sizes.\r\n");
        text.Append("' #TYPE,key,region,label,folder,standard,grade,shape,unit,description prefix\r\n");
        text.Append("' key,size label,file name,values in the shape's order and the type's unit\r\n");
        text.Append("' The type and the standard are added to the file name, as in 26.9x2.0_CHS_AS-NZS1163.\r\n");
        text.Append("' A new key needs its own #TYPE line first. Delete the rows you don't change.\r\n");
        foreach (var shape in Shapes)
        {
            text.Append("' shape ").Append(shape).Append(": ").Append(string.Join(' ', ProfileShapes.Keys(shape))).Append("\r\n");
        }

        foreach (var t in catalogue)
        {
            text.Append("#TYPE,").Append(string.Join(',', new[] { t.Key, t.Region, t.Label, t.Folder, t.Standard, t.Grade }.Select(Field)))
                .Append(',').Append(t.Shape).Append(',').Append(t.Unit).Append(',').Append(Field(t.Prefix)).Append("\r\n");
            foreach (var s in t.Sizes)
            {
                text.Append(Field(t.Key)).Append(',').Append(Field(s.Label)).Append(',').Append(Field(s.FileName));
                foreach (var v in s.Values)
                {
                    text.Append(',').Append(v.ToString("R", CultureInfo.InvariantCulture));
                }

                text.Append("\r\n");
            }
        }

        return text.ToString();
    }

    private static string Field(string s) =>
        s.AsSpan().IndexOfAny(",;\"") >= 0 ? "\"" + s.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : s;

    /// <summary>A semicolon outside quotes makes the line semicolon separated.</summary>
    private static bool DelimiterIsSemicolon(string line)
    {
        var quoted = false;
        foreach (var c in line)
        {
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (c == ';' && !quoted)
            {
                return true;
            }
        }

        return false;
    }

    private static List<string> Split(string line, char delimiter)
    {
        var fields = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c != '"')
                {
                    current.Append(c);
                }
                else if (i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    quoted = false;
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == delimiter)
            {
                fields.Add(current.ToString().Trim());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        fields.Add(current.ToString().Trim());
        return fields;
    }
}
