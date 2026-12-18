using System.Globalization;

namespace FastenerStudio.Core.Macros;

/// <summary>
/// A macro written for one CAD system and run by its adapter, rather than a text macro handed to the CAD
/// system. It says what it is and what it can be told; the adapter holds the code.
/// </summary>
public sealed record NativeMacro(MacroEntry Entry, IReadOnlyList<MacroSetting> Settings)
{
    /// <summary>The longest text a setting may hold (a path).</summary>
    public const int MaxText = 400;

    /// <summary>The settings to run with: what was given, checked, over the macro's own values. Nothing is
    /// resolved if anything is wrong.</summary>
    /// <param name="given">By setting name; one left out keeps the macro's own value.</param>
    public (IReadOnlyDictionary<string, string>? Values, IReadOnlyList<string> Problems) Resolve(IReadOnlyDictionary<string, string>? given)
    {
        var values = Settings.ToDictionary(s => s.Name, s => s.Value, StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var (name, value) in given ?? new Dictionary<string, string>())
        {
            var setting = Settings.FirstOrDefault(s => s.Name == name);
            if (setting is null)
            {
                problems.Add($"There is no setting “{name}”.");
                continue;
            }

            if (Check(setting, value) is { } problem)
            {
                problems.Add(problem);
                continue;
            }

            values[name] = setting.Type == "number" ? double.Parse(value, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture) : value;
        }

        return problems.Count > 0 ? (null, problems) : (values, problems);
    }

    private static string? Check(MacroSetting setting, string value) => setting.Type switch
    {
        "flag" => value is "True" or "False" ? null : $"{setting.Name} must be True or False.",
        "number" => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n)
            ? null
            : $"{setting.Name} must be a number.",
        "choice" => setting.Choices.Contains(value) ? null : $"{setting.Name} must be one of: {string.Join(", ", setting.Choices)}.",
        _ => value.Length > MaxText || value.Any(char.IsControl) ? $"{setting.Name} must be one line of text." : null,
    };
}
