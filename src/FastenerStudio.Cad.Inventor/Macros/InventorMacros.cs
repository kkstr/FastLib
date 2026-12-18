using System.Collections;
using FastenerStudio.Core.Macros;
using Inventor;
using IOPath = System.IO.Path;

namespace FastenerStudio.Cad.Inventor.Macros;

/// <summary>A macro can't do what was asked (nothing selected, the wrong kind of document): the message is for the user.</summary>
internal sealed class MacroException(string message) : Exception(message);

/// <summary>What a running macro has to work with.</summary>
internal sealed class MacroContext(Application app, IReadOnlyDictionary<string, string> values)
{
    private readonly List<string> _lines = [];

    public Application App { get; } = app;

    public string Text(string setting) => values[setting].Trim();

    public bool Flag(string setting) => values[setting] == "True";

    public double Number(string setting) => double.Parse(values[setting], System.Globalization.CultureInfo.InvariantCulture);

    public Document Active => App.ActiveDocument ?? throw new MacroException("Open a document first.");

    /// <summary>The active document as a kind of document, or a message saying which is wanted.</summary>
    public T ActiveAs<T>(string wanted) where T : class => Active as T ?? throw new MacroException($"Open {wanted} first.");

    /// <summary>What is selected, of one kind.</summary>
    public List<T> Selected<T>() where T : class
    {
        var found = new List<T>();
        if (App.ActiveDocument is { } document)
        {
            foreach (var item in (IEnumerable)document.SelectSet)
            {
                if (item is T wanted)
                {
                    found.Add(wanted);
                }
            }
        }

        return found;
    }

    /// <summary>A line of what the macro did.</summary>
    public MacroContext Say(string line)
    {
        _lines.Add(line);
        return this;
    }

    public string Report(string fallback) => _lines.Count == 0 ? fallback : string.Join('\n', _lines);

    /// <summary>The folder a macro writes to: the one given, else beside the active document, else Documents. It
    /// must exist.</summary>
    public string Folder(string setting)
    {
        var given = Text(setting);
        var folder = given.Length > 0
            ? given
            : App.ActiveDocument is { } d && d.FullFileName.Length > 0 && IOPath.IsPathRooted(d.FullFileName)
                ? IOPath.GetDirectoryName(d.FullFileName)!
                : System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments);
        return Directory.Exists(folder) ? folder : throw new MacroException($"The folder {folder} doesn’t exist.");
    }

    /// <summary>The name of the active document without its extension; for a new document, its title.</summary>
    public string ActiveName => IOPath.GetFileNameWithoutExtension(Active.DisplayName);
}

/// <summary>A macro of the library: what it is, and the code that does it.</summary>
internal sealed record InventorMacro(NativeMacro Info, Func<MacroContext, string> Run);

/// <summary>
/// The macros ported to Inventor from CodeStack's SOLIDWORKS library (Xarial, MIT licence): each does what the
/// original does, written against Inventor's own object model. Their names, categories and pages are the
/// originals'; what they say and do is Inventor's.
/// </summary>
internal static class InventorMacros
{
    public static IReadOnlyList<InventorMacro> All { get; } =
    [
        .. ModelMacros.All,
        .. AssemblyMacros.All,
        .. DrawingMacros.All,
        .. FileMacros.All,
        .. SketchMacros.All,
        .. SelectionMacros.All,
        .. ParameterMacros.All,
        .. DrawingDataMacros.All,
    ];

    public static InventorMacro? Find(string id) => All.FirstOrDefault(m => m.Info.Entry.Id == id);

    /// <summary>A macro ported from the library's <paramref name="from"/>.</summary>
    public static InventorMacro Port(string from, string summary, string notes, IReadOnlyList<MacroSetting> settings,
        IReadOnlyList<string> cautions, Func<MacroContext, string> run)
    {
        var original = MacroLibrary.Find(from) ?? throw new InvalidOperationException($"The library has no macro “{from}”.");
        var entry = new MacroEntry(original.Id, original.Name, original.Group, summary, notes, original.Url, null, cautions);
        return new InventorMacro(new NativeMacro(entry, settings), run);
    }

    public static MacroSetting Flag(string name, bool value, string note) => new(name, "flag", value ? "True" : "False", note, []);

    public static MacroSetting Text(string name, string value, string note) => new(name, "text", value, note, []);

    public static MacroSetting Number(string name, double value, string note) =>
        new(name, "number", value.ToString("R", System.Globalization.CultureInfo.InvariantCulture), note, []);

    public static MacroSetting Choice(string name, string value, string note, params string[] choices) => new(name, "choice", value, note, choices);

    public const string DeletesThings = "Deletes things";
    public const string WritesFiles = "Saves or writes files";
    public const string ClosesDocuments = "Closes documents";

    /// <summary>Centimetres (Inventor's unit) a length in the unit chosen makes.</summary>
    public static double ToCm(double value, string unit) => unit switch
    {
        "mm" => value / 10,
        "m" => value * 100,
        "in" => value * 2.54,
        _ => value,
    };

    /// <summary>Millimetres a length in Inventor's centimetres makes, in the unit chosen.</summary>
    public static double FromCm(double cm, string unit) => unit switch
    {
        "mm" => cm * 10,
        "m" => cm / 100,
        "in" => cm / 2.54,
        _ => cm,
    };

    // Not a field: the macros' lists are built while this class is still being set up
    public static string[] Units => ["mm", "cm", "m", "in"];

    /// <summary>A value for a CSV file: quoted when it holds a comma, quote or line break.</summary>
    public static string Csv(string value) => value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
}
