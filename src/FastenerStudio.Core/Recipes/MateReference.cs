namespace FastenerStudio.Core.Recipes;

public enum MateAlignment
{
    Any,

    /// <summary>Face to face (a head or nut seating on a surface).</summary>
    AntiAligned,
}

/// <summary>
/// Where a part seats, so it snaps into holes in an assembly: the flat face square to the axis at
/// <see cref="SeatingFaceZ"/> (coincident) and the cylinder of <see cref="CylinderRadiusMm"/> (concentric).
/// Inventor makes one iMate of this name for each. SOLIDWORKS makes only the first, named "Default": a
/// reference with its own name would mate only to the same name on the other part.
/// A missing reference never stops a build: the adapter reports a warning.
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
