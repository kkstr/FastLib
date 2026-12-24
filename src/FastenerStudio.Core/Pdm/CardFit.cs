namespace FastenerStudio.Core.Pdm;

/// <summary>A variable of the vault's data card.</summary>
/// <param name="Properties">The file's custom properties it is read from, tried in order.</param>
/// <param name="Source">"property", or "mass" or "material" when it is read from the model.</param>
public sealed record CardVariable(string Name, IReadOnlyList<string> Properties, string Source = "property");

/// <summary>One property of a part made here, and the card variable that shows it (null: none does).</summary>
public sealed record CardLine(string Property, string? Variable);

/// <summary>How the properties of the parts made here fit the data card of a vault.</summary>
public static class CardFit
{
    /// <summary>The properties worth searching a vault by. The rest (pitch, radii, loads ...) stays in the file only.</summary>
    public static IReadOnlyList<string> Properties { get; } =
        ["Description", "PartName", "Material", "Standard", "Size", "Grade", "Thread", "Designation", "Supplier"];

    public static IReadOnlyList<CardLine> Lines(IReadOnlyList<CardVariable> variables)
    {
        ArgumentNullException.ThrowIfNull(variables);
        return [.. Properties.Select(p => new CardLine(p, variables.FirstOrDefault(v => Reads(v, p))?.Name))];
    }

    private static bool Reads(CardVariable variable, string property) =>
        variable.Source != "mass" && variable.Properties.Contains(property, StringComparer.OrdinalIgnoreCase)
        || variable.Source == "material" && property == "Material";
}
