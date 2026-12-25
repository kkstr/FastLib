namespace FastenerStudio.Core.Pdm;

/// <summary>A vault call failed (not installed, not logged in, no permission, a file in use ...).</summary>
public sealed class VaultException : Exception
{
    public VaultException(string message)
        : base(message)
    {
    }

    public VaultException(string message, Exception inner)
        : base(message, inner)
    {
    }

    public VaultException()
    {
    }
}

/// <param name="InVault">The file is in the vault (not just on the disk under the vault's folder).</param>
/// <param name="CheckedOutBy">Who has it checked out, or null.</param>
/// <param name="CheckedOutHere">It is checked out on this computer (so it can be written and checked in).</param>
/// <param name="State">The workflow state, when the vault says.</param>
/// <param name="Revision">The revision, when the vault says.</param>
public sealed record VaultFileInfo(bool InVault, string? CheckedOutBy = null, bool CheckedOutHere = false,
    string? State = null, string? Revision = null)
{
    public static VaultFileInfo NotInVault { get; } = new(false);

    public bool CheckedOut => CheckedOutBy is not null;

    /// <summary>Checked out, and not on this computer: it can't be replaced.</summary>
    public bool LockedByOther => CheckedOut && !CheckedOutHere;

    /// <summary>Why the vault won't have this file replaced or added at this place, or null: it holds the name somewhere
    /// else, or the file is released.</summary>
    public string? Refusal { get; init; }

    /// <summary>Where the vault's copy belongs on this computer, when that isn't the path that was asked about.</summary>
    public string? Elsewhere { get; init; }

    /// <summary>The vault's folder that has it, when the vault says.</summary>
    public string? Folder { get; init; }

    /// <summary>What it is called in the vault, which differs after a rename.</summary>
    public string? VaultName { get; init; }

    public string? PartNumber { get; init; }

    /// <summary>This computer's copy holds something that the vault doesn't. Null = the vault can't say.</summary>
    public bool? HasChanges { get; init; }
}

/// <param name="Connected">Logged in to the vault.</param>
/// <param name="Vault">The vault's name.</param>
/// <param name="Root">The vault's local folder (the root of the local view).</param>
public sealed record VaultStatus(bool Connected, string Message, string? Vault = null, string? Root = null);

/// <summary>
/// The vault as the program needs it: a PDM system behind it, or a fake in tests. Calls may be slow and may
/// throw <see cref="VaultException"/>. Paths are local paths under the vault's folder.
/// </summary>
public interface IVaultAdapter
{
    /// <summary>The PDM system's name, for messages.</summary>
    string Name => "The vault";

    /// <summary>Holds each file name once in the whole vault, whatever the folder.</summary>
    bool NamesAreUnique => false;

    /// <summary><see cref="InspectAll"/> costs about as much as looking at one file.</summary>
    bool InspectsManyAtOnce => false;

    /// <summary>A file that couldn't be added is not in the vault at all, not even as one that waits for a check-in.</summary>
    bool AddsWhollyOrNotAtAll => false;

    /// <summary>The same as <see cref="Inspect"/> for many files, in the same order.</summary>
    IReadOnlyList<VaultFileInfo> InspectAll(IReadOnlyList<string> paths) => [.. paths.Select(Inspect)];

    /// <summary>Logs in to the vault (if it isn't) and says what it found.</summary>
    VaultStatus Connect(string vaultName);

    /// <summary>What the vault says about one file; read-only.</summary>
    VaultFileInfo Inspect(string path);

    /// <summary>Checks the file out (and gets its latest version), so it can be written.</summary>
    void CheckOut(string path);

    /// <summary>Gives up a check-out that was made for a save, putting the vault's version back.</summary>
    void UndoCheckOut(string path);

    /// <summary>Replaces this computer's copy, which a save has spoiled, by the vault's version. A check-out stays.</summary>
    void PutBack(string path) => throw new VaultException($"{Name} can't put it back from here.");

    /// <summary>Sets the card variables (when there are any) and checks the file, checked out here, in.</summary>
    /// <returns>Something the user should know, or null.</returns>
    string? CheckIn(string path, IReadOnlyDictionary<string, string> variables, string comment);

    /// <summary>Adds a new file to the vault (making its folders if need be), sets its card variables and leaves it checked in.</summary>
    /// <returns>Something the user should know, or null.</returns>
    string? AddFile(string path, IReadOnlyDictionary<string, string> variables, string comment);
}
