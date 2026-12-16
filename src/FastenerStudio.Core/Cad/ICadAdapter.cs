namespace FastenerStudio.Core.Cad;

/// <summary>
/// One CAD system (SOLIDWORKS, Inventor, ...). Owns all unit, plane, template,
/// material and property-name differences. Grows stage by stage (see CLAUDE.md).
/// </summary>
public interface ICadAdapter
{
    /// <summary>Short display name, e.g. "SOLIDWORKS".</summary>
    string Name { get; }

    /// <summary>Attaches to (or starts) the CAD system and reports what it is.</summary>
    CadConnectionInfo Connect();
}

/// <param name="IsConnected">True when the CAD system answered.</param>
/// <param name="Product">e.g. "SOLIDWORKS".</param>
/// <param name="Version">Version as reported by the CAD system, or null when not connected.</param>
/// <param name="Message">Human-readable status or error for the UI.</param>
public sealed record CadConnectionInfo(bool IsConnected, string Product, string? Version, string Message);
