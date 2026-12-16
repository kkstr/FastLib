namespace FastenerStudio.Core.Recipes;

public enum ThreadKind
{
    /// <summary>Real helical geometry (SOLIDWORKS Thread feature). Heavy in big assemblies.</summary>
    Modelled,

    /// <summary>Annotation only: light, shows in drawings.</summary>
    Cosmetic,
}

/// <summary>
/// A metric thread on an existing cylinder (external) or bore (internal) about model Z. The adapter finds
/// the circular edge of radius <see cref="DiameterMm"/>/2 nearest <see cref="StartZ"/> and threads toward
/// <see cref="EndZ"/>. DiameterMm is the modelled cylinder: major d for a screw, minor D1 for a nut bore.
/// <see cref="CosmeticDiameterMm"/> is the other one (minor d3 on a screw, major d in a nut).
/// A modelled thread runs up to the flat face at <see cref="BoundingFaceZ"/>, stopping short at EndZ
/// (blind ends crept into the head in the VBA macro).
/// </summary>
/// <param name="SizeLabel">e.g. "M10".</param>
/// <param name="Callout">e.g. "M10x1.25 LH", for the cosmetic thread note and properties.</param>
/// <param name="RunoutDepthMm">Partially threaded: depth of the runout cut at the thread end; 0 = none.</param>
/// <param name="OverrunMm">Carry a modelled thread this far past the bounding face (a free end); 0 = stop there.</param>
public sealed record ThreadFeature(
    string Name,
    ThreadKind Kind,
    bool External,
    string SizeLabel,
    string Callout,
    double DiameterMm,
    double CosmeticDiameterMm,
    double PitchMm,
    bool LeftHanded,
    double StartZ,
    double EndZ,
    double BoundingFaceZ,
    double RunoutDepthMm = 0,
    double OverrunMm = 0) : RecipeOperation(Name)
{
    public double LengthMm => Math.Abs(EndZ - StartZ);

    public override IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (DiameterMm <= 0 || CosmeticDiameterMm <= 0 || (External ? CosmeticDiameterMm >= DiameterMm : CosmeticDiameterMm <= DiameterMm))
        {
            errors.Add("Thread diameters are invalid.");
        }

        if (PitchMm <= 0 || PitchMm >= DiameterMm / 2)
        {
            errors.Add("Thread pitch is invalid.");
        }

        if (LengthMm < PitchMm)
        {
            errors.Add("Thread is shorter than one pitch.");
        }

        if (Kind == ThreadKind.Modelled && Math.Abs(BoundingFaceZ - StartZ) < LengthMm - 1e-6)
        {
            errors.Add("The thread runs past its bounding face.");
        }

        if (RunoutDepthMm < 0)
        {
            errors.Add("Runout depth is negative.");
        }

        if (OverrunMm < 0 || (OverrunMm > 0 && Math.Abs(BoundingFaceZ - EndZ) > 1e-6))
        {
            errors.Add("A thread can only overrun a face it ends on.");
        }

        return errors;
    }
}
