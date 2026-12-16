namespace FastenerStudio.Core;

/// <summary>
/// The core works in millimetres. Adapters convert at the CAD boundary
/// (SOLIDWORKS API uses metres).
/// </summary>
public static class Units
{
    public const double MetresPerMillimetre = 0.001;

    public static double MmToMetres(double mm) => mm * MetresPerMillimetre;

    public static double MetresToMm(double metres) => metres / MetresPerMillimetre;
}
