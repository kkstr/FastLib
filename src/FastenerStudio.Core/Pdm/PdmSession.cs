using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Pdm;

/// <summary>What PDM mode needs to know: the vault, and the names of the card variables to fill.</summary>
/// <param name="VaultName">As PDM lists it.</param>
/// <param name="VaultRoot">The vault's local folder; everything saved in PDM mode is under it.</param>
/// <param name="CheckInComment">Goes with every check-in.</param>
public sealed record PdmConfig(string VaultName, string VaultRoot, string CheckInComment, string? PartNumberVariable = null,
    string? DescriptionVariable = null, string? MaterialVariable = null, string? StandardVariable = null)
{
    /// <summary>The library's folder in the vault. A part that is somewhere else in it is used where it is; one in any
    /// other folder of the vault is left alone. Null = only the folder that is saved in.</summary>
    public string? LibraryRoot { get; init; }
}

/// <summary>What a batch would do in the vault. Counts are of valid parts only.</summary>
/// <param name="Add">Not in the vault yet: saved and added.</param>
/// <param name="CheckOut">In the vault: checked out, replaced and checked in again (when replacing).</param>
/// <param name="LockedByOthers">Checked out by someone else (or on another computer): never touched.</param>
/// <param name="Outside">Would be saved outside the vault's folder: refused.</param>
/// <param name="LockedList">The first few of those locked, with who has them.</param>
/// <param name="Refused">The vault has them somewhere else or released: left alone.</param>
/// <param name="RefusedList">The first few of those, with why.</param>
/// <param name="Limited">Not every part was looked up (too many to ask the vault about before starting).</param>
public sealed record PdmPlan(int Add, int CheckOut, int LockedByOthers, int Outside, IReadOnlyList<string> LockedList,
    bool Limited, int Refused, IReadOnlyList<string> RefusedList)
{
    /// <summary>How many of <see cref="CheckOut"/> are in another folder of the library, and which folders those are.</summary>
    public int Elsewhere { get; init; }

    public IReadOnlyList<string> ElsewhereFolders { get; init; } = [];

    /// <summary>In the vault, but not a file in the folder that is saved in: those of <see cref="CheckOut"/>, and those left alone.</summary>
    public int NotHere { get; init; }

    public int NotHereLeftAlone { get; init; }
}

/// <summary>
/// PDM mode's rules, over whatever vault there is. A file is checked out only when the new part has been built and
/// is about to be saved, and checked in (or added) only once it is saved: a part that fails the geometry check, or
/// a save that fails, leaves the vault as it was.
/// </summary>
public sealed class PdmSession(IVaultAdapter vault, PdmConfig config)
{
    /// <summary>Asking the vault about more parts than this before a batch starts takes too long.</summary>
    public const int MaxPlanned = 500;

    public PdmConfig Config { get; } = config;

    public IVaultAdapter Vault { get; } = vault;

    /// <summary>Whether the path is under the vault's folder.</summary>
    public bool IsInsideVault(string path) => IsInside(path, Config.VaultRoot);

    private static bool IsInside(string path, string folder)
    {
        ArgumentNullException.ThrowIfNull(path);
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The vault has the file in another folder of the library: that one is worked on.</summary>
    private bool UsedElsewhere(VaultFileInfo info) =>
        info.Elsewhere is { } at && Config.LibraryRoot is { } library && IsInside(at, library);

    /// <summary>Looks up one file before it is worked on.</summary>
    public PdmFile Begin(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!IsInsideVault(path))
        {
            return new PdmFile(this, path, VaultFileInfo.NotInVault,
                $"{path} is not inside the vault's folder ({Config.VaultRoot}). Choose a folder in the vault.");
        }

        var info = Vault.Inspect(path);
        return UsedElsewhere(info) ? Known(info.Elsewhere!, Vault.Inspect(info.Elsewhere!)) : Known(path, info);
    }

    private PdmFile Known(string path, VaultFileInfo info) => new(this, path, info,
        info.LockedByOther ? $"Checked out by {info.CheckedOutBy}: left as it was." : info.Refusal);

    /// <summary>What a batch of these items would do, asking the vault about each (up to <see cref="MaxPlanned"/>).</summary>
    public PdmPlan Plan(IReadOnlyList<Batch.BatchItem> items, string folder)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(folder);
        int add = 0, checkOut = 0, locked = 0, outside = 0, refused = 0;
        var lockedList = new List<string>();
        var refusedList = new List<string>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var wanted = items.Where(i => i.IsValid && i.FileName.Length > 0).ToList();
        var asked = wanted.Take(Vault.InspectsManyAtOnce ? int.MaxValue : MaxPlanned).ToList();
        var paths = asked.Select(i => Batch.BatchRunner.PathFor(folder, i)).ToList();
        // Everything is under the one folder, so this is only false for all of them at once
        var inside = paths.All(IsInsideVault);
        var infos = inside ? Vault.InspectAll(paths).ToList() : [];
        var moved = Enumerable.Range(0, infos.Count).Where(i => UsedElsewhere(infos[i])).ToList();
        if (moved.Count > 0)
        {
            var there = Vault.InspectAll([.. moved.Select(i => infos[i].Elsewhere!)]);
            for (var i = 0; i < moved.Count; i++)
            {
                infos[moved[i]] = there[i];
            }
        }

        var elsewhere = new List<string>();
        int notHere = 0, notHereLeftAlone = 0;
        void Refuse(Batch.BatchItem item, string why)
        {
            refused++;
            if (refusedList.Count < 5)
            {
                refusedList.Add($"{item.Label}: {why}");
            }
        }

        foreach (var (item, index) in asked.Select((item, index) => (item, index)))
        {
            if (!inside)
            {
                outside++;
                continue;
            }

            var file = Known(paths[index], infos[index]);
            if (Vault.NamesAreUnique && !names.Add(item.FileName))
            {
                Refuse(item, "another part of this batch has the same file name.");
                continue;
            }

            var gone = file.Info.InVault && !File.Exists(paths[index]);
            if (file.Info.LockedByOther)
            {
                notHereLeftAlone += gone ? 1 : 0;
                locked++;
                if (lockedList.Count < 5)
                {
                    lockedList.Add($"{item.Label} ({file.Info.CheckedOutBy})");
                }
            }
            else if (file.Blocked is { } why)
            {
                notHereLeftAlone += gone ? 1 : 0;
                Refuse(item, why);
            }
            else if (file.Info.InVault)
            {
                checkOut++;
                notHere += gone ? 1 : 0;
                if (moved.Contains(index))
                {
                    elsewhere.Add(file.Info.Folder ?? "");
                }
            }
            else
            {
                add++;
            }
        }

        return new PdmPlan(add, checkOut, locked, outside, lockedList, wanted.Count > asked.Count, refused, refusedList)
        {
            Elsewhere = elsewhere.Count,
            ElsewhereFolders = [.. elsewhere.Distinct(StringComparer.OrdinalIgnoreCase).Take(3)],
            NotHere = notHere,
            NotHereLeftAlone = notHereLeftAlone,
        };
    }

    /// <summary>The card variables to fill for a part: only those whose names have been set.</summary>
    public IReadOnlyDictionary<string, string> Variables(PartRecipe? recipe, string fileStem)
    {
        var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void Put(string? name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrEmpty(value))
            {
                variables[name.Trim()] = value;
            }
        }

        string? Property(string key) => recipe?.Properties.TryGetValue(key, out var v) == true ? v : null;
        Put(Config.PartNumberVariable, fileStem);
        Put(Config.DescriptionVariable, Property("Description"));
        Put(Config.MaterialVariable, recipe?.Material ?? Property("Material"));
        Put(Config.StandardVariable, Property("Standard"));
        return variables;
    }
}

/// <summary>One file in a vault operation: look, check out, save (by the caller), then check in or add, or roll back.</summary>
public sealed class PdmFile
{
    private readonly PdmSession _session;
    private bool _checkedOutByUs;

    internal PdmFile(PdmSession session, string path, VaultFileInfo info, string? blocked)
    {
        _session = session;
        Path = path;
        Info = info;
        Blocked = blocked;
    }

    public string Path { get; }

    public VaultFileInfo Info { get; }

    /// <summary>Why this file must not be worked on, or null.</summary>
    public string? Blocked { get; }

    /// <summary>When adding fails, the vault has nothing of the file, so the one on the disk can go too.</summary>
    public bool LeavesNothingWhenAddingFails => _session.Vault.AddsWhollyOrNotAtAll;

    /// <summary>The file is in the vault and read-only until it is checked out.</summary>
    public bool NeedsCheckOut => Blocked is null && Info is { InVault: true, CheckedOutHere: false };

    /// <summary>Call once the new part is built and the file is about to be written.</summary>
    public void BeforeSave()
    {
        if (NeedsCheckOut)
        {
            _session.Vault.CheckOut(Path);
            _checkedOutByUs = true;
        }
    }

    /// <summary>Call once the file is saved: sets the card variables and checks it in, or adds it to the vault.</summary>
    /// <returns>Something the user should know, or null.</returns>
    public string? Commit(PartRecipe? recipe)
    {
        var variables = _session.Variables(recipe, System.IO.Path.GetFileNameWithoutExtension(Path));
        var comment = _session.Config.CheckInComment;
        var said = Info.InVault
            ? _session.Vault.CheckIn(Path, variables, comment)
            : _session.Vault.AddFile(Path, variables, comment);
        _checkedOutByUs = false;
        return said;
    }

    /// <summary>The part wasn't saved: give up the check-out this made, so the vault holds what it did.</summary>
    public void Rollback()
    {
        if (_checkedOutByUs)
        {
            try
            {
                _session.Vault.UndoCheckOut(Path);
            }
            catch (VaultException)
            {
                // Nothing more can be done from here; the file stays checked out to the user, who can undo it in PDM.
            }

            _checkedOutByUs = false;
        }
    }
}
