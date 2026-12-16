namespace FastenerStudio.Core.Recipes;

public enum MateAlignment
{
    Any,

    /// <summary>Face to face (a head or nut seating on a surface).</summary>
    AntiAligned,
}

/// <summary>
/// Named mate reference so parts snap into holes in an assembly: primary = the flat face square to the
/// axis at <see cref="SeatingFaceZ"/> (coincident), secondary = the cylinder of <see cref="CylinderRadiusMm"/>
/// (concentric). A missing reference never stops a build: the adapter reports a warning.
/// </summary>
public sealed record MateReference(string Name, double? SeatingFaceZ, double CylinderRadiusMm, MateAlignment SeatingAlignment)
    : RecipeOperation(Name)
{
    /// <summary>Make the cylinder the first (primary) reference and the face the second, as the bearing
    /// macro does.</summary>
    public bool CylinderFirst { get; init; }

    public override IReadOnlyList<string> Validate() =>
        CylinderRadiusMm > 0 ? [] : ["Cylinder radius must be positive."];
}
