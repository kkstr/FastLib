using FastenerStudio.Core.Preview;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Cad;

/// <summary>
/// One CAD system (SOLIDWORKS, Inventor, ...). Owns all unit, plane, template, material and
/// property-name differences. Calls are made from a single thread; implementations need not be thread-safe.
/// </summary>
public interface ICadAdapter
{
    /// <summary>Short display name, e.g. "SOLIDWORKS".</summary>
    string Name { get; }

    /// <summary>What the page sends to say which CAD system it means: "solidworks", "inventor".</summary>
    string Id => Name.ToLowerInvariant();

    /// <summary>The extension of a saved part, with its dot.</summary>
    string PartExtension => ".SLDPRT";

    /// <summary>Can make and test weldment profile files.</summary>
    bool SupportsProfiles => true;

    /// <summary>Can cut a real helical thread; otherwise a modelled thread is built as a cosmetic one.</summary>
    bool SupportsModelledThreads => true;

    /// <summary>Can read the components of an open assembly (<see cref="ScanAssembly"/>).</summary>
    bool SupportsAssemblyScan => false;

    /// <summary>Whether it can build the balls or rollers and cage of a bearing (patterned revolves).</summary>
    bool SupportsBearingInternals => false;

    /// <summary>Gear teeth (<see cref="Recipes.ToothCut"/>) can be cut; a rack needs none.</summary>
    bool SupportsGearTeeth => false;

    /// <summary>Can run the macros of the library (<see cref="Macros.MacroLibrary"/>).</summary>
    bool SupportsMacros => false;

    /// <summary>Runs a text (.swb) macro on whatever is open, and returns when the macro does. What it did is
    /// not known here.</summary>
    /// <param name="toFront">Called with the CAD system's window before the macro starts.</param>
    /// <exception cref="CadException">The CAD system isn't running, or the macro didn't start.</exception>
    void RunMacro(string path, Action<nint> toFront) => throw new CadException("run macro", $"Macros can't be run in {Name}.");

    /// <summary>Macros written for this CAD system, which the adapter runs itself (<see cref="RunNativeMacro"/>).</summary>
    IReadOnlyList<Macros.NativeMacro> NativeMacros => [];

    /// <summary>Runs one of <see cref="NativeMacros"/> on whatever is open, with its settings already checked
    /// (<see cref="Macros.NativeMacro.Resolve"/>), and says what it did.</summary>
    /// <param name="toFront">Called with the CAD system's window before the macro starts.</param>
    /// <exception cref="CadException">The CAD system isn't running, or the macro couldn't do what it was asked.</exception>
    string RunNativeMacro(string id, IReadOnlyDictionary<string, string> values, Action<nint> toFront) =>
        throw new CadException("run macro", $"{Name} has no macros of its own.");

    /// <summary>Describes the components of the assembly in front, changing nothing.</summary>
    /// <exception cref="CadException">No assembly is in front, or this CAD system can't be read.</exception>
    AssemblyScan ScanAssembly() => throw new CadException("scan assembly", $"Scanning an assembly isn't available for {Name} yet.");

    /// <summary>The folders this CAD system searches for one purpose (see <see cref="Library.FileLocations"/>' keys).</summary>
    /// <exception cref="CadException">The CAD system isn't running, or has no such list.</exception>
    IReadOnlyList<string> GetFileLocation(string key) => throw new CadException("file locations", $"{Name} has no file locations FastLib can set.");

    /// <summary>Replaces one of those lists. Changes only that list.</summary>
    /// <exception cref="CadException">The CAD system isn't running, refuses the change, or has no such list.</exception>
    void SetFileLocation(string key, IReadOnlyList<string> folders) => throw new CadException("file locations", $"{Name} has no file locations FastLib can set.");

    /// <summary>Asks the CAD system to show files that were just saved in its libraries (SOLIDWORKS: the Design Library pane).
    /// Never throws: a CAD system that can't, or a refresh that fails, just leaves the pane as it was.</summary>
    void RefreshLibraries()
    {
    }

    /// <summary>A few useful materials from this CAD system's own library, for the page to offer (any other name
    /// can be typed).</summary>
    IReadOnlyList<CadMaterial> Materials() => [];

    /// <summary>The CAD system's logo as a PNG, shown on the drawing to say which system it is for; null when
    /// there is none. Read from the local install. Safe to call from any thread.</summary>
    byte[]? Logo() => null;

    /// <summary>Attaches to a running CAD session if there is one. Never starts the CAD system.</summary>
    CadConnectionInfo GetStatus();

    /// <summary>Attaches to the CAD system, starting it if it is not running (can take a minute).</summary>
    CadConnectionInfo Connect();

    /// <summary>
    /// Builds the recipe as a new document and leaves it open and unsaved (saving is always an
    /// explicit user choice).
    /// </summary>
    /// <exception cref="CadException">The CAD system is not connected or a step failed.</exception>
    CadBuildResult Build(PartRecipe recipe);

    /// <summary>
    /// Saves a document this adapter built. Never overwrites a read-only (PDM checked-in) file or a file
    /// open in the CAD system; asks (returns <see cref="CadSaveStatus.Exists"/>) unless overwrite is true.
    /// </summary>
    CadSaveResult Save(string documentTitle, string path, bool overwrite);

    /// <summary>True when the file at this path is open in the CAD system (so it can't be replaced).</summary>
    bool IsOpen(string path);

    /// <summary>Closes a document this adapter built, discarding unsaved changes (used by batch). Does
    /// nothing for any other document.</summary>
    void Close(string documentTitle);

    /// <summary>Inserts a saved weldment profile as a structural member on a 100 mm line in a scratch part,
    /// measures it and closes the part again without saving.</summary>
    CadMemberTest TestWeldmentProfile(string path);

    /// <summary>Triangle mesh of a document this adapter built, in mm (the "exact preview").</summary>
    PreviewMesh GetMesh(string documentTitle);
}

/// <param name="Name">What the core and the recipe call it: the SOLIDWORKS library's name.</param>
/// <param name="Label">What this CAD system calls it.</param>
public sealed record CadMaterial(string Name, string Label);

public enum CadSaveStatus
{
    Saved,
    Exists,
    ReadOnly,
    OpenInCad,
    NotFound,
    Failed,
}

/// <param name="Status">What happened.</param>
/// <param name="Message">Human-readable result for the UI.</param>
/// <param name="Path">Saved file path, when saved.</param>
/// <param name="DocumentTitle">Document title after saving (it changes to the file name).</param>
/// <param name="CheckInFailed">Saved, but the vault doesn't have it: saving the document again tries again.</param>
public sealed record CadSaveResult(CadSaveStatus Status, string Message, string? Path = null, string? DocumentTitle = null,
    bool CheckInFailed = false);

/// <param name="IsConnected">True when the CAD system answered.</param>
/// <param name="Product">e.g. "SOLIDWORKS".</param>
/// <param name="Version">Version for display, e.g. "2026 SP2.1"; null when not connected.</param>
/// <param name="Message">Human-readable status for the UI.</param>
public sealed record CadConnectionInfo(bool IsConnected, string Product, string? Version, string Message);

/// <param name="DocumentTitle">Title of the new, unsaved document.</param>
/// <param name="Measured">The built solid as measured by the CAD system; null if it has no solid body.</param>
/// <param name="Warnings">Things that did not stop the build but should be reported.</param>
/// <param name="FeatureTree">The part's features after the build ("Name (type)"), so a build can be
/// checked without looking at the CAD system.</param>
public sealed record CadBuildResult(string DocumentTitle, MeasuredGeometry? Measured, IReadOnlyList<string> Warnings, IReadOnlyList<string> FeatureTree)
{
    /// <summary>For a sketch-only part: the profile sketch as measured.</summary>
    public MeasuredSketch? Sketch { get; init; }
}

/// <summary>A CAD operation failed. <see cref="Step"/> says where, for the error message.</summary>
public sealed class CadException : Exception
{
    public CadException(string step, string message, Exception? innerException = null)
        : base(message, innerException) => Step = step;

    public CadException() : this("", "CAD operation failed.") { }

    public CadException(string message) : this("", message) { }

    public CadException(string message, Exception innerException) : this("", message, innerException) { }

    public string Step { get; }

    /// <summary>The unfinished document a failed build left open, when there is one.</summary>
    public string? DocumentTitle { get; init; }
}
