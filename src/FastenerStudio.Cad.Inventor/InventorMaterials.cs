namespace FastenerStudio.Cad.Inventor;

/// <summary>
/// The core names materials as the SOLIDWORKS library does. These are the nearest names in Inventor's
/// libraries (English); Note is set when it isn't the same material, so the build can say so.
/// </summary>
internal static class InventorMaterials
{
    private static readonly Dictionary<string, (string Name, bool Substitute)> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Plain Carbon Steel"] = ("Steel, Carbon", false),
        ["Alloy Steel"] = ("Steel, Alloy", false),
        ["AISI 1020"] = ("Steel, Mild", false),
        ["7075-T6 (SN)"] = ("Aluminum 7075", false),
        ["Tin Bearing Bronze"] = ("Bronze, Soft Tin", false),
        ["POM Acetal Copolymer"] = ("Acetal Resin, Black", false),
        ["AISI 304"] = ("Stainless Steel AISI 304", false),
        ["AISI 316 Stainless Steel Sheet (SS)"] = ("Stainless Steel, Austenitic", true),
        ["Ductile Iron"] = ("Iron, Ductile", false),
        ["Gray Cast Iron"] = ("Iron, Gray", false),
        ["6061 Alloy"] = ("Aluminum 6061", false),
        ["Brass"] = ("Brass, Soft Yellow", false),
        ["Nylon 6/10"] = ("Nylon 6/6", true),
        ["Rubber"] = ("Rubber, Nitrile", false), // the core's NBR
        ["Silicon Rubber"] = ("Rubber, Silicone", false),
        ["VITON"] = ("Rubber", true),
        ["EPDM"] = ("Rubber", true),
        ["NEOPRENE"] = ("Rubber", true),
    };

    // What the page offers, by the core's names; those Inventor's libraries lack are left out
    public static readonly string[] Useful =
    [
        "Plain Carbon Steel", "AISI 1020", "Alloy Steel", "AISI 304", "AISI 316 Stainless Steel Sheet (SS)", "6061 Alloy",
        "7075-T6 (SN)", "Brass", "Tin Bearing Bronze", "Gray Cast Iron", "Ductile Iron", "Nylon 6/10", "POM Acetal Copolymer",
    ];

    /// <summary>The library name to look for, and whether it only stands in for the one asked for.</summary>
    public static (string Name, bool Substitute) For(string material) =>
        Names.TryGetValue(material, out var found) ? found : (material, false);
}
