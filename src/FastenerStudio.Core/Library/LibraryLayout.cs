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

    /// <summary>The library in a PDMLite vault: folders people browse, so one for each tab and without this program's name.</summary>
    public static LibraryPaths InPdmLite(string vaultRoot, string? folder)
    {
        var root = InVault(vaultRoot, string.IsNullOrWhiteSpace(folder) ? PdmLiteName : folder).Root;
        string In(LibraryTab tab) => Path.Combine(root, tab.Label);
        return new LibraryPaths(root, root, In(LibraryTab.Weldments), In(LibraryTab.Bolts), In(LibraryTab.Bearings)) { ByTab = true };
    }

    /// <summary>Each tab's parts have a folder of their own, instead of one for everything that isn't a bearing or a profile.</summary>
    public bool ByTab { get; private init; }

    /// <summary>The folder for what a tab makes.</summary>
    public string For(LibraryTab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        return ByTab ? Path.Combine(Root, tab.Label)
            : tab == LibraryTab.Weldments ? WeldmentProfiles
            : tab == LibraryTab.Bearings ? Bearings
            : Parts;
    }

    /// <summary>Every folder to make.</summary>
    public IReadOnlyList<string> All => ByTab
        ? [Root, .. LibraryTab.All.Select(For)]
        : [Root, DesignLibraryEntry, WeldmentProfiles, Parts, Bearings];
}

/// <summary>A CAD system's list of folders for one purpose (the Design Library, the weldment profiles), and what it becomes.</summary>
/// <param name="Key">One of <see cref="FileLocations"/>' keys.</param>
public sealed record FileLocationChange(string Key, string Label, IReadOnlyList<string> Current, IReadOnlyList<string> After)
{
    public bool Changes => !Current.SequenceEqual(After, StringComparer.OrdinalIgnoreCase);

    /// <summary>With a vault: the folders that aren't in it, and whether they stay in the list.</summary>
    public IReadOnlyList<OutsideFolder> Outside { get; init; } = [];
}

public enum FolderOrigin
{
    /// <summary>The CAD system came with it.</summary>
    Cad,

    /// <summary>FastLib's own library from before the vault.</summary>
    FastLib,

    /// <summary>Somebody added it.</summary>
    Own,
}

/// <summary>A folder in one of the CAD system's lists that isn't in the vault.</summary>
public sealed record OutsideFolder(string Path, FolderOrigin Origin, bool Keep);

/// <summary>What the CAD system's lists were before the vault's folders took over, and the folders that were put in.</summary>
public sealed record VaultLocationsBackup(IReadOnlyDictionary<string, string[]> Before, IReadOnlyDictionary<string, string[]> Added);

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

    private static readonly (string Key, string Label)[] Lists = [(DesignLibrary, "Design Library"), (WeldmentProfiles, "Weldment profiles")];

    private static bool Same(string a, string b) => string.Equals(Plain(a), Plain(b), StringComparison.OrdinalIgnoreCase);

    // These are Windows paths, also where the core is tested on Linux
    private static string Plain(string path) => path.Trim().TrimEnd('\\', '/');

    /// <summary>
    /// What each list becomes with the library in a vault: the vault's folder first, and of the others only those that are
    /// to stay. Without a choice the CAD system's own and FastLib's earlier ones go, so that no standard part comes from
    /// outside the vault, and folders that somebody added stay.
    /// </summary>
    /// <param name="backup">From when the vault's folders were put in, or null when they weren't.</param>
    /// <param name="keep">The folders to keep in each list, or null for the usual choice.</param>
    /// <param name="cadFolders">Where the CAD system's installer puts its own files.</param>
    public static IReadOnlyList<FileLocationChange> PlanVault(LibraryPaths library, IReadOnlyDictionary<string, IReadOnlyList<string>> current,
        VaultLocationsBackup? backup, IReadOnlyDictionary<string, string[]>? keep, IReadOnlyList<string> cadFolders)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(cadFolders);
        return [.. Lists.Select(list =>
        {
            var now = current.TryGetValue(list.Key, out var all) ? all : [];
            var before = backup?.Before.GetValueOrDefault(list.Key);
            var entry = list.Key == DesignLibrary ? library.DesignLibraryEntry : library.WeldmentProfiles;
            string[] ours = [entry, .. backup?.Added.GetValueOrDefault(list.Key) ?? []];
            var outside = new List<OutsideFolder>();
            foreach (var folder in (string[])[.. before ?? [], .. now])
            {
                if (ours.Any(o => Same(o, folder)) || outside.Exists(o => Same(o.Path, folder)))
                {
                    continue;
                }

                var origin = Origin(folder, cadFolders);
                var stays = keep is not null ? keep.GetValueOrDefault(list.Key)?.Any(k => Same(k, folder)) == true
                    : before is not null ? now.Any(n => Same(n, folder))
                    : origin == FolderOrigin.Own;
                outside.Add(new OutsideFolder(folder, origin, stays));
            }

            return new FileLocationChange(list.Key, list.Label, now, [entry, .. outside.Where(o => o.Keep).Select(o => o.Path)]) { Outside = outside };
        })];
    }

    private static FolderOrigin Origin(string folder, IReadOnlyList<string> cadFolders)
    {
        var path = Plain(folder);
        if (path.Split('\\', '/').Contains(LibraryPaths.DefaultName, StringComparer.OrdinalIgnoreCase))
        {
            return FolderOrigin.FastLib;
        }

        return cadFolders.Any(c => Same(c, path) || path.StartsWith(Plain(c) + '\\', StringComparison.OrdinalIgnoreCase)) ? FolderOrigin.Cad : FolderOrigin.Own;
    }

    /// <summary>A list as it was before the vault's folder was put in, with what somebody has added to it since at the end.</summary>
    public static IReadOnlyList<string> PutBack(string key, IReadOnlyList<string> current, VaultLocationsBackup backup)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(backup);
        var before = backup.Before.GetValueOrDefault(key) ?? [];
        var ours = backup.Added.GetValueOrDefault(key) ?? [];
        return [.. before, .. current.Where(c => !before.Any(b => Same(b, c)) && !ours.Any(o => Same(o, c)))];
    }
}
