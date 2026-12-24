namespace FastenerStudio.Core.Library;

/// <summary>
/// The folder FastLib keeps its own library in, kept apart from SOLIDWORKS' default design library and weldment
/// profile folders. By default it sits in the program's folder (easy to copy or export); with a PDM vault it sits in
/// the vault's local folder, so the parts are stored vault-side.
/// </summary>
/// <param name="Root">The library's folder.</param>
/// <param name="DesignLibraryEntry">Added to SOLIDWORKS' Design Library locations; named "FastLib" so it is distinct from SOLIDWORKS' own libraries in the pane. Holds the parts and bearings; batch libraries go in Parts too.</param>
/// <param name="WeldmentProfiles">Added to SOLIDWORKS' weldment profile locations (the page saves to <c>&lt;this&gt;\&lt;standard&gt;\&lt;type&gt;</c>).</param>
public sealed record LibraryPaths(string Root, string DesignLibraryEntry, string WeldmentProfiles, string Parts, string Bearings)
{
    /// <summary>The folder's name when none is chosen.</summary>
    public const string DefaultName = "FastLib Library";

    public static LibraryPaths At(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        var entry = Path.Combine(root, "FastLib");
        return new LibraryPaths(root, entry, Path.Combine(root, "Weldment Profiles"),
            Path.Combine(entry, "Parts"), Path.Combine(entry, "Bearings"));
    }

    /// <summary>The library next to the program.</summary>
    public static LibraryPaths InProgram(string programFolder) => At(Path.Combine(programFolder, DefaultName));

    /// <summary>The library beside SOLIDWORKS' own design library (same parent folder), apart from it.</summary>
    public static LibraryPaths NextTo(string designLibrary)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(designLibrary);
        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(designLibrary.Trim()))
            ?? throw new ArgumentException("A drive's root has no folder beside it.", nameof(designLibrary));
        return At(Path.Combine(parent, DefaultName));
    }

    /// <summary>The library inside the vault's local folder; <paramref name="folder"/> is relative to it (or a path already inside it).</summary>
    public static LibraryPaths InVault(string vaultRoot, string? folder)
    {
        var name = string.IsNullOrWhiteSpace(folder) ? DefaultName : folder.Trim().Trim('"');
        return At(Path.IsPathRooted(name) ? name : Path.Combine(vaultRoot, name));
    }

    /// <summary>The folder for bought and standard parts in a PDMLite vault when none is chosen.</summary>
    public const string PdmLiteName = "Hardware";

    /// <summary>The library in a PDMLite vault: folders people browse, so by what is in them and without this program's name.</summary>
    public static LibraryPaths InPdmLite(string vaultRoot, string? folder)
    {
        var root = InVault(vaultRoot, string.IsNullOrWhiteSpace(folder) ? PdmLiteName : folder).Root;
        return new LibraryPaths(root, root, Path.Combine(root, "Weldments"), Path.Combine(root, "Fasteners"), Path.Combine(root, "Bearings"));
    }

    /// <summary>Every folder to make.</summary>
    public IReadOnlyList<string> All => [Root, DesignLibraryEntry, WeldmentProfiles, Parts, Bearings];
}

/// <summary>A CAD system's list of folders for one purpose (the Design Library, the weldment profiles), and what it becomes.</summary>
/// <param name="Key">One of <see cref="FileLocations"/>' keys.</param>
public sealed record FileLocationChange(string Key, string Label, IReadOnlyList<string> Current, IReadOnlyList<string> After)
{
    public bool Changes => !Current.SequenceEqual(After, StringComparer.OrdinalIgnoreCase);
}

public static class FileLocations
{
    public const string DesignLibrary = "design-library";
    public const string WeldmentProfiles = "weldment-profiles";

    /// <summary>A CAD system keeps a list as one text with ';' between the folders.</summary>
    public static IReadOnlyList<string> Split(string? text) =>
        [.. (text ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];

    public static string Join(IEnumerable<string> folders) => string.Join(';', folders);

    /// <summary>The list with the folder at its end: unless it is already there, and nothing else touched or reordered.</summary>
    public static IReadOnlyList<string> Added(IReadOnlyList<string> current, string folder)
    {
        ArgumentNullException.ThrowIfNull(current);
        static string Bare(string path) => Path.TrimEndingDirectorySeparator(path.Trim());
        return current.Any(c => string.Equals(Bare(c), Bare(folder), StringComparison.OrdinalIgnoreCase))
            ? current
            : [.. current, folder];
    }

    /// <summary>SOLIDWORKS' own design library out of its list: the entry named "Design Library" (the first one if none is).</summary>
    public static string? Default(IReadOnlyList<string> designLibraries)
    {
        ArgumentNullException.ThrowIfNull(designLibraries);
        return designLibraries.FirstOrDefault(d => string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(d)), "Design Library", StringComparison.OrdinalIgnoreCase))
            ?? (designLibraries.Count > 0 ? designLibraries[0] : null);
    }

    /// <summary>What each list becomes once the library is added.</summary>
    public static IReadOnlyList<FileLocationChange> Plan(LibraryPaths library, IReadOnlyDictionary<string, IReadOnlyList<string>> current)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(current);
        IReadOnlyList<string> Now(string key) => current.TryGetValue(key, out var list) ? list : [];
        return
        [
            new(DesignLibrary, "Design Library", Now(DesignLibrary), Added(Now(DesignLibrary), library.DesignLibraryEntry)),
            new(WeldmentProfiles, "Weldment profiles", Now(WeldmentProfiles), Added(Now(WeldmentProfiles), library.WeldmentProfiles)),
        ];
    }
}
