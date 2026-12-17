using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FastenerStudio.Core.Macros;

/// <summary>A constant at the top of a macro that is there to be changed: a layer name, a folder, an option.</summary>
/// <param name="Type">"text", "number", "flag", "choice" (one of <see cref="Choices"/>) or "name" (one of
/// SOLIDWORKS' named values, such as swLengthUnit_e.swMM).</param>
/// <param name="Value">What the macro has now.</param>
/// <param name="Note">The macro's own comment on it.</param>
public sealed record MacroSetting(string Name, string Type, string Value, string Note, IReadOnlyList<string> Choices);

/// <summary>A macro of the library.</summary>
/// <param name="Notes">How to use it, from its page.</param>
/// <param name="Url">Its page on the web.</param>
/// <param name="Blocked">Why it can't be run from here; null if it can.</param>
/// <param name="Cautions">What it does that is hard to take back, found in its code.</param>
public sealed record MacroEntry(
    string Id, string Name, string Group, string Summary, string Notes, string Url, string? Blocked,
    IReadOnlyList<string> Cautions);

/// <summary>A macro to run: its text, or why it can't be made.</summary>
public sealed record MacroText(string? Text, IReadOnlyList<string> Problems);

/// <summary>
/// CodeStack's library of SOLIDWORKS macros (MIT licence, in codestack/LICENSE.md), made by
/// tools/import-codestack.py and built into the program.
/// </summary>
public static partial class MacroLibrary
{
    private const string Prefix = "codestack/";

    private sealed record Stored(
        string Id, string Name, string Group, string Summary, string Notes, string Url, string? Blocked,
        IReadOnlyList<string> Files, string? Folder);

    private sealed record Index(string Source, string Commit, string Date, IReadOnlyList<Stored> Macros);

    private static readonly Lazy<(Index Index, Dictionary<string, (MacroEntry Entry, Stored Stored)> ById)> Library = new(Load);

    /// <summary>The day the macros were taken from their source.</summary>
    public static string Date => Library.Value.Index.Date;

    public static IReadOnlyList<MacroEntry> All => [.. Library.Value.Index.Macros.Select(m => Library.Value.ById[m.Id].Entry)];

    public static MacroEntry? Find(string id) => Library.Value.ById.TryGetValue(id, out var found) ? found.Entry : null;

    /// <summary>The macro's source as published; empty where it has none (it isn't VBA).</summary>
    public static string Source(string id)
    {
        if (!Library.Value.ById.TryGetValue(id, out var found) || found.Stored.Files.Count == 0)
        {
            return "";
        }

        return string.Join("\n\n", found.Stored.Files.Select(file => Resource(Prefix + found.Stored.Folder + "/" + file).Trim('\n')));
    }

    public static IReadOnlyList<MacroSetting> Settings(string id) => Parse(Source(id)).Select(p => p.Setting).ToList();

    /// <summary>The macro with the settings given put in, ready to run as a text (.swb) macro.</summary>
    /// <param name="values">By setting name; a setting left out keeps the macro's own value.</param>
    public static MacroText Text(string id, IReadOnlyDictionary<string, string>? values = null)
    {
        if (Find(id) is not { } macro)
        {
            return new MacroText(null, ["There is no such macro."]);
        }

        if (macro.Blocked is not null)
        {
            return new MacroText(null, [macro.Blocked]);
        }

        return Apply(Source(id), values ?? new Dictionary<string, string>());
    }

    /// <summary>Puts setting values into a macro's source. Every value is checked first: it becomes code.</summary>
    public static MacroText Apply(string source, IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(values);
        var settings = Parse(source).ToList();
        var problems = values.Keys.Where(k => settings.All(s => s.Setting.Name != k))
            .Select(k => $"The macro has no setting called {k}.").ToList();
        var text = new StringBuilder(source);
        // From the end, so the places found earlier stay where they were
        foreach (var (setting, start, length) in settings.OrderByDescending(s => s.Start))
        {
            if (!values.TryGetValue(setting.Name, out var value) || value == setting.Value)
            {
                continue;
            }

            if (Literal(setting, value) is { } literal)
            {
                text.Remove(start, length).Insert(start, literal);
            }
            else
            {
                problems.Add($"{setting.Name}: “{value}” is not a {Wanted(setting)}.");
            }
        }

        if (problems.Count > 0)
        {
            return new MacroText(null, problems);
        }

        // SOLIDWORKS reads the file in the old one-byte way
        var safe = text.ToString().Select(c => c > 255 ? '?' : c).ToArray();
        return new MacroText(new string(safe).ReplaceLineEndings("\r\n"), []);
    }

    private static string Wanted(MacroSetting setting) => setting.Type switch
    {
        "number" => "number",
        "flag" => "True or False",
        "choice" => "one of its choices",
        "name" => "SOLIDWORKS value name or a whole number",
        _ => "single line of text",
    };

    private static string? Literal(MacroSetting setting, string value) => setting.Type switch
    {
        "text" => value.Length <= 500 && !value.Any(char.IsControl) ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : null,
        "number" => Number().IsMatch(value) && double.TryParse(value, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? value : null,
        "flag" => value is "True" or "False" ? value : null,
        "choice" => setting.Choices.Contains(value) ? value : null,
        "name" => NamedValue().IsMatch(value) ? value : null,
        _ => null,
    };

    /// <summary>The settings of a macro and where each one's value is written.</summary>
    private static IEnumerable<(MacroSetting Setting, int Start, int Length)> Parse(string source)
    {
        var enums = EnumBlock().Matches(source).ToDictionary(
            m => m.Groups[1].Value,
            m => (IReadOnlyList<string>)[.. m.Groups[2].Value.Split('\n')
                .Select(l => l.Split('\'')[0].Split('=')[0].Trim())
                .Where(l => l.Length > 0 && !l.StartsWith('#'))
                .Select(member => $"{m.Groups[1].Value}.{member}")],
            StringComparer.OrdinalIgnoreCase);

        // Only those outside every procedure: the ones inside are the macro's own workings
        var procedure = Procedure().Match(source);
        var end = procedure.Success ? procedure.Index : source.Length;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in Constant().Matches(source))
        {
            var (name, value) = (match.Groups["name"].Value, match.Groups["value"]);
            if (match.Index >= end || Internal().IsMatch(name) || !seen.Add(name))
            {
                continue;
            }

            var written = value.Value;
            var note = match.Groups["note"].Value.Trim();
            IReadOnlyList<string> choices = [];
            string type;
            var current = written;
            if (written.StartsWith('"'))
            {
                type = "text";
                current = written[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal);
            }
            else if (written is "True" or "False")
            {
                type = "flag";
            }
            else if (written.Contains('.', StringComparison.Ordinal) && enums.TryGetValue(written.Split('.')[0], out var members) && members.Contains(written))
            {
                (type, choices) = ("choice", members);
            }
            else if (written.Contains("_e.", StringComparison.Ordinal) && NamedValue().IsMatch(written))
            {
                type = "name";
            }
            else if (Number().IsMatch(written))
            {
                type = "number";
            }
            else
            {
                continue; // worked out from something else: not to be typed over
            }

            yield return (new MacroSetting(name, type, current, note, choices), value.Index, value.Length);
        }
    }

    private static List<string> Cautions(string source)
    {
        var code = string.Join('\n', source.Split('\n').Where(l => !l.TrimStart().StartsWith('\'')));
        List<string> found = [];
        if (Deletes().IsMatch(code))
        {
            found.Add("Deletes things");
        }

        if (Saves().IsMatch(code))
        {
            found.Add("Saves or writes files");
        }

        if (Closes().IsMatch(code))
        {
            found.Add("Closes documents");
        }

        if (Prints().IsMatch(code))
        {
            found.Add("Prints");
        }

        return found;
    }

    private static string Resource(string name)
    {
        using var stream = typeof(MacroLibrary).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"{name} is not built into the program.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    private static (Index, Dictionary<string, (MacroEntry, Stored)>) Load()
    {
        var index = JsonSerializer.Deserialize<Index>(Resource(Prefix + "library.json"), JsonSerializerOptions.Web)
            ?? throw new InvalidOperationException("The macro library is empty.");
        var byId = new Dictionary<string, (MacroEntry, Stored)>(StringComparer.Ordinal);
        foreach (var m in index.Macros)
        {
            var source = m.Files.Count == 0 ? ""
                : string.Join('\n', m.Files.Select(f => Resource(Prefix + m.Folder + "/" + f)));
            byId.Add(m.Id, (new MacroEntry(m.Id, m.Name, m.Group, m.Summary, m.Notes, m.Url, m.Blocked, Cautions(source)), m));
        }

        return (index, byId);
    }

    // A constant with its value: text in quotes, or one word
    [GeneratedRegex("""^[ \t]*(?:(?:Public|Private)[ \t]+)?Const[ \t]+(?<name>\w+)(?:[ \t]+As[ \t]+\w+)?[ \t]*=[ \t]*(?<value>"(?:[^"\n]|"")*"|[^ \t\n'"]+)[ \t]*(?:'(?<note>[^\n]*))?$""", RegexOptions.Multiline)]
    private static partial Regex Constant();

    [GeneratedRegex(@"^[ \t]*(?:(?:Public|Private)[ \t]+)?(?:Sub|Function|Property)[ \t]", RegexOptions.Multiline)]
    private static partial Regex Procedure();

    [GeneratedRegex(@"^[ \t]*(?:(?:Public|Private)[ \t]+)?Enum[ \t]+(\w+)[ \t]*\n(.*?)^[ \t]*End Enum", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex EnumBlock();

    // Fixed quantities, and the names of command line arguments
    [GeneratedRegex(@"^(PI|S_OK|S_FALSE|ARG_\w+)$")]
    private static partial Regex Internal();

    [GeneratedRegex(@"^-?\d+(\.\d+)?([eE]-?\d+)?$")]
    private static partial Regex Number();

    [GeneratedRegex(@"^([A-Za-z]\w*\.[A-Za-z]\w*|-?\d+)$")]
    private static partial Regex NamedValue();

    [GeneratedRegex(@"DeleteSelection|EditDelete|DeleteFeature|DeleteConfiguration|DeleteAllEquations|\.Delete2?\b|\bDeleteMate|DeleteBodies", RegexOptions.IgnoreCase)]
    private static partial Regex Deletes();

    [GeneratedRegex(@"\.Save3\b|\.SaveAs\w*\b|\.Save\b|SaveBMP|SaveToFile|SaveToDXF|ExportToDWG|\bFor (Output|Append)\b|ExportToFile", RegexOptions.IgnoreCase)]
    private static partial Regex Saves();

    [GeneratedRegex(@"\bCloseDoc\b|CloseAllDocuments|QuitDoc", RegexOptions.IgnoreCase)]
    private static partial Regex Closes();

    [GeneratedRegex(@"PrintOut\d?\b|PrintDirect", RegexOptions.IgnoreCase)]
    private static partial Regex Prints();
}
