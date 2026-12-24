namespace FastenerStudio.Core.Recipes;

/// <summary>
/// CAD-neutral description of one part: ordered operations in millimetres, about the part axis
/// (<see cref="PartRecipe.Axis"/>). CAD adapters turn this into a native part; nothing here knows about any CAD API.
/// </summary>
/// <param name="Name">Display name, e.g. "Test cylinder".</param>
/// <param name="Operations">Built in order.</param>
/// <param name="Properties">Custom properties to write to the part (name to value).</param>
/// <param name="Expected">What the finished solid should measure, when the builder can compute it.
/// Used to self-check a CAD build.</param>
/// <param name="Material">Material name (SOLIDWORKS Materials library naming); null = leave the template's.</param>
public sealed record PartRecipe(
    string Name,
    IReadOnlyList<RecipeOperation> Operations,
    IReadOnlyDictionary<string, string> Properties,
    ExpectedGeometry? Expected = null,
    string? Material = null)
{
    /// <summary>File name without extension, by the macro's naming rules: a new part is titled with it
    /// (it is still unsaved). Null = leave the CAD system's own name.</summary>
    public string? FileStem { get; init; }

    /// <summary>What goes into the file: the properties, and the part's name under PartName, which data cards and the
    /// title blocks of drawings read. A builder that has one of its own keeps it.</summary>
    public IReadOnlyDictionary<string, string> FileProperties =>
        Properties.ContainsKey("PartName") ? Properties : new Dictionary<string, string>(Properties) { ["PartName"] = Name };

    /// <summary>The model axis the part is built about: Z for fasteners, Y for bearings (as the macros).</summary>
    public PartAxis Axis { get; init; } = PartAxis.Z;

    /// <summary>For a sketch-only part (a weldment profile): what the sketch should measure.</summary>
    public ExpectedSketch? ExpectedSketch { get; init; }

    /// <summary>Structural problems that would make any CAD build fail. Empty when valid.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(Name))
        {
            errors.Add("Recipe has no name.");
        }

        if (Operations.Count == 0)
        {
            errors.Add("Recipe has no operations.");
        }

        foreach (var duplicate in Operations.GroupBy(o => o.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            errors.Add($"Operation name '{duplicate.Key}' is used more than once.");
        }

        foreach (var op in Operations)
        {
            errors.AddRange(op.Validate().Select(e => $"{op.Name}: {e}"));
        }

        return errors;
    }
}

public enum PartAxis
{
    Z,
    Y,
}

/// <summary>One step of a recipe. Names become feature names in the CAD tree, so keep them unique.</summary>
public abstract record RecipeOperation(string Name)
{
    public abstract IReadOnlyList<string> Validate();
}

/// <summary>A point of a revolve profile: Z along the part axis (whichever model axis that is), R the radius (R &gt;= 0), in mm.</summary>
public readonly record struct ProfilePoint(double Z, double R);

/// <summary>Expected solid after the build, in mm / mm³. Volume is null when it can't be computed exactly
/// (e.g. a modelled thread); the extents are always checked. Volume and extents are over all bodies.</summary>
/// <param name="VolumeTolerance">How far, as a fraction, the built volume may be out, and
/// <paramref name="LengthTolerance"/> the extents, mm: more than the usual only where the CAD system can only
/// approximate a surface.</param>
public sealed record ExpectedGeometry(double? VolumeMm3, Box3 BoundsMm, int Bodies = 1,
    double VolumeTolerance = GeometryCheck.VolumeRelativeTolerance, double LengthTolerance = GeometryCheck.LengthToleranceMm);

/// <summary>Axis-aligned box in mm.</summary>
public readonly record struct Box3(double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ);
