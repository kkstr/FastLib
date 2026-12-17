namespace FastenerStudio.Core.Gears;

public enum GearKind
{
    Spur,
    Helical,
    Internal,
    Rack,
    Worm,
    Wheel,
}

/// <summary>One of the choices of a field that is picked from a list.</summary>
public sealed record GearChoice(double Value, string Label);

/// <summary>A value the page asks for. The page draws these as they come, so it holds no gear data of its own.</summary>
/// <param name="Unit">"mm", "°" or empty.</param>
public sealed record GearField(string Key, string Label, string Unit, double Default, IReadOnlyList<GearChoice>? Choices = null);

public sealed record GearMaterial(string Id, string Label, string CadName);

/// <param name="Group">The ribbon group: "Cylindrical", "Rack" or "Worm drive".</param>
public sealed record GearType(string Id, GearKind Kind, string Label, string ShortName, string Group,
    IReadOnlyList<GearField> Fields, IReadOnlyList<GearMaterial> Materials);

/// <summary>
/// The kinds of gear offered. Proportions follow the ISO 53 basic rack (addendum 1 module, dedendum 1.25);
/// tooth flanks are representative (a single arc through three points of the involute), not exact.
/// </summary>
public static class GearData
{
    /// <summary>The modules in everyday use (the ISO 54 range); any other only draws a note.</summary>
    public static readonly IReadOnlyList<double> CommonModules = [1, 1.25, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10, 12, 16, 20, 25, 32];

    private static readonly GearMaterial Steel = new("steel", "Carbon steel", "Plain Carbon Steel");
    private static readonly GearMaterial AlloySteel = new("alloy", "Alloy steel", "Alloy Steel");
    private static readonly GearMaterial Stainless = new("stainless", "Stainless 304", "AISI 304");
    private static readonly GearMaterial Brass = new("brass", "Brass", "Brass");
    private static readonly GearMaterial Bronze = new("bronze", "Bronze", "Tin Bearing Bronze");
    private static readonly GearMaterial Nylon = new("nylon", "Nylon", "Nylon 6/10");
    private static readonly GearMaterial CastIron = new("iron", "Grey cast iron", "Gray Cast Iron");

    private static readonly IReadOnlyList<GearMaterial> Usual = [Steel, AlloySteel, Stainless, CastIron, Brass, Nylon];
    private static readonly IReadOnlyList<GearMaterial> ForWorm = [AlloySteel, Steel, Stainless];
    private static readonly IReadOnlyList<GearMaterial> ForWheel = [Bronze, Brass, CastIron, Nylon, Steel];

    private static GearField Module() => new("module", "Module", "mm", 2);

    private static GearField Teeth(double value) => new("teeth", "Teeth", "", value);

    private static GearField Angle() => new("pressureAngle", "Pressure angle", "°", 20,
        [new(14.5, "14.5°"), new(20, "20° (standard)"), new(25, "25°")]);

    private static GearField Hand() => new("hand", "Hand", "", 1, [new(1, "Right hand"), new(-1, "Left hand")]);

    private static GearField Width(double value) => new("width", "Face width", "mm", value);

    private static GearField Bore(double value) => new("bore", "Bore (0 = none)", "mm", value);

    private static GearField HubDiameter() => new("hubDiameter", "Hub diameter (0 = none)", "mm", 0);

    private static GearField HubLength() => new("hubLength", "Hub length", "mm", 0);

    private static GearField Starts() => new("starts", "Worm starts", "", 1, [new(1, "1 start"), new(2, "2 starts"), new(3, "3 starts"), new(4, "4 starts")]);

    private static GearField WormDiameter() => new("diameter", "Worm pitch diameter", "mm", 20);

    public static IReadOnlyList<GearType> Types { get; } =
    [
        new("spur", GearKind.Spur, "Spur gear / pinion", "Spur", "Cylindrical",
            [Module(), Teeth(20), Angle(), Width(20), Bore(10), HubDiameter(), HubLength()], Usual),
        new("helical", GearKind.Helical, "Helical gear", "Helical", "Cylindrical",
            [Module(), Teeth(20), Angle(), new("helixAngle", "Helix angle", "°", 15), Hand(), Width(20), Bore(10), HubDiameter(), HubLength()], Usual),
        new("internal", GearKind.Internal, "Internal (ring) gear", "Ring", "Cylindrical",
            [Module(), Teeth(60), Angle(), Width(15), new("rim", "Rim beyond the roots", "mm", 5)], Usual),
        new("rack", GearKind.Rack, "Gear rack", "Rack", "Rack",
            [Module(), Angle(), new("length", "Length", "mm", 201.062), Width(20), new("height", "Height, back to tip", "mm", 20)], Usual),
        new("worm", GearKind.Worm, "Worm", "Worm", "Worm drive",
            [Module(), Starts(), Angle(), Hand(), WormDiameter(), new("length", "Threaded length", "mm", 40), Bore(8)], ForWorm),
        new("wheel", GearKind.Wheel, "Worm wheel", "Wheel", "Worm drive",
            [Module(), Teeth(30), Starts(), Angle(), Hand(), WormDiameter(), Width(14), Bore(10), HubDiameter(), HubLength()], ForWheel),
    ];

    public static GearType? Find(string? id) => Types.FirstOrDefault(t => t.Id == id);
}
