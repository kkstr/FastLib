namespace FastenerStudio.Core.Cad;

/// <summary>The size of something round with a hole through it, mm: a bearing, or anything shaped like one.</summary>
public sealed record RoundSize(double Bore, double Outside, double Width);

/// <summary>A component of the open assembly, as the CAD system describes it.</summary>
/// <param name="Name">The instance, e.g. "6204-1".</param>
/// <param name="File">Its file's name without extension.</param>
/// <param name="Properties">The custom properties that say what it is.</param>
/// <param name="Size">Measured, when it is round with a bore; otherwise null.</param>
public sealed record ScannedComponent(
    string Name, string File, IReadOnlyDictionary<string, string> Properties, RoundSize? Size,
    IReadOnlyList<ScannedComponent> Children);

/// <param name="Title">The assembly that was read.</param>
/// <param name="Warnings">What could not be read.</param>
public sealed record AssemblyScan(string Title, IReadOnlyList<ScannedComponent> Components, IReadOnlyList<string> Warnings);
