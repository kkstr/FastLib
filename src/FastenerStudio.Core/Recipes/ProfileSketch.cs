namespace FastenerStudio.Core.Recipes;

/// <summary>A sketch curve in the model XY plane, mm.</summary>
public abstract record SketchCurve;

public sealed record SketchLineCurve(PlanePoint From, PlanePoint To) : SketchCurve;

/// <summary>Circular arc from <see cref="From"/> to <see cref="To"/> through <see cref="Mid"/>.</summary>
public sealed record SketchArcCurve(PlanePoint From, PlanePoint To, PlanePoint Mid) : SketchCurve;

public sealed record SketchCircleCurve(PlanePoint Centre, double Radius) : SketchCurve;

/// <summary>Curves joined end to end into one closed loop (or one circle).</summary>
public sealed record SketchLoop(IReadOnlyList<SketchCurve> Curves, bool Construction = false);

/// <summary>
/// One sketch on the Front Plane: the closed loops of a weldment profile plus points to use as pierce
/// points. No solid is made.
/// </summary>
public sealed record ProfileSketch(string Name, IReadOnlyList<SketchLoop> Loops, IReadOnlyList<PlanePoint> Points)
    : RecipeOperation(Name)
{
    public override IReadOnlyList<string> Validate() =>
        Loops.Any(l => !l.Construction && l.Curves.Count > 0) ? [] : ["The profile has no outline."];
}

/// <summary>What a finished profile sketch should measure.</summary>
/// <param name="Curves">Lines, arcs and circles, construction ones included.</param>
/// <param name="LengthMm">Total length of the outline curves.</param>
/// <param name="ConstructionLengthMm">Total length of the construction curves.</param>
/// <param name="AreaMm2">Material area: the outside less the holes (checked by the structural member test).</param>
public sealed record ExpectedSketch(int Curves, double LengthMm, double ConstructionLengthMm, double AreaMm2);

/// <summary>A sketch as measured by the CAD system.</summary>
public sealed record MeasuredSketch(int Curves, double LengthMm, double ConstructionLengthMm);
