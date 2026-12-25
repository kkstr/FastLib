using FastenerStudio.Core.Fasteners;

namespace FastenerStudio.Core.Library;

/// <summary>
/// A tab of the ribbon that makes parts. In a PDMLite vault the parts of each tab have a folder of their own, named as the
/// tab (owner, 2026-12-25). This is the one place that says which part belongs to which tab.
/// </summary>
/// <param name="Page">The page's own name for the tab (web/src/App.tsx).</param>
/// <param name="Label">As the ribbon shows it, and the folder's name.</param>
public sealed record LibraryTab(string Page, string Label)
{
    public static LibraryTab Bolts { get; } = new("bolts", "Bolts & Screws");

    public static LibraryTab Nuts { get; } = new("nuts", "Nuts & Washers");

    /// <summary>Circlips, seals and pins.</summary>
    public static LibraryTab Misc { get; } = new("misc", "Misc Hardware");

    public static LibraryTab Weldments { get; } = new("profiles", "Weldments");

    public static LibraryTab Bearings { get; } = new("bearings", "Bearings");

    public static LibraryTab Gears { get; } = new("gears", "Gears");

    public static IReadOnlyList<LibraryTab> All { get; } = [Bolts, Nuts, Misc, Weldments, Bearings, Gears];

    public static LibraryTab? Find(string? page) => All.FirstOrDefault(t => t.Page == page);

    public static LibraryTab For(FastenerType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.Group switch
        {
            "Hex head" or "Socket head" or "Set screws" => Bolts,
            "Nuts" or "Washers" => Nuts,
            "Pins" => Misc,
            _ => throw new InvalidOperationException($"No tab offers the group {type.Group}."),
        };
    }
}
