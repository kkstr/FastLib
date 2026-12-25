using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using FastenerStudio.Core.Pdm;
using Microsoft.CSharp.RuntimeBinder;

namespace FastenerStudio.App;

/// <summary>
/// SOLIDWORKS PDM through its COM API, late bound: the program is built without the PDM interop DLLs (they come with
/// the PDM client, which not every computer has), so every call here is checked at run time, not by the compiler.
/// All calls run one at a time on a dedicated STA thread, as the CAD calls do.
/// <b>Not yet tried against a real vault</b>: test it in a vault that isn't the production one first.
/// </summary>
internal sealed class EpdmVault : IVaultAdapter, IDisposable
{
    private const string ProgId = "ConisioLib.EdmVault";
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);

    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _thread;
    private dynamic? _vault;
    private string? _name;

    public EpdmVault()
    {
        _thread = new Thread(() =>
        {
            foreach (var work in _queue.GetConsumingEnumerable())
            {
                work();
            }
        })
        { IsBackground = true, Name = "PDM" };
        if (OperatingSystem.IsWindows()) // elsewhere only in tests
        {
            _thread.SetApartmentState(ApartmentState.STA);
        }

        _thread.Start();
    }

    public VaultStatus Connect(string vaultName) => Run("log in", () => ConnectOnThread(vaultName));

    public VaultFileInfo Inspect(string path) => Run("look up a file", () => InspectOnThread(path));

    public void CheckOut(string path) => Run("check out", () =>
    {
        var (file, folder) = Find(path);
        if (file is null || folder is null)
        {
            throw new VaultException($"{path} is not in the vault.");
        }

        file.LockFile((int)folder.ID, 0, 0);
        return 0;
    });

    public void UndoCheckOut(string path) => Run("undo the check-out", () =>
    {
        var (file, _) = Find(path);
        file?.UndoLockFile(0, false);
        return 0;
    });

    public string? CheckIn(string path, IReadOnlyDictionary<string, string> variables, string comment) => Run("check in", () =>
    {
        var (file, _) = Find(path);
        if (file is null)
        {
            throw new VaultException($"{path} is not in the vault.");
        }

        if (variables.Count > 0)
        {
            SetVariables(file, variables);
        }

        file.UnlockFile(0, comment, 0);
        return (string?)null;
    });

    public string? AddFile(string path, IReadOnlyDictionary<string, string> variables, string comment) => Run("add a file", () =>
    {
        var folder = EnsureFolder(Path.GetDirectoryName(path)!);
        object? added = folder.AddFile(0, path, string.Empty, 0);
        _ = added;
        var (file, found) = Find(path);
        if (file is null || found is null)
        {
            throw new VaultException($"{path} was added, but the vault does not list it.");
        }

        if (variables.Count > 0)
        {
            if (!(bool)file.IsLocked)
            {
                file.LockFile((int)found.ID, 0, 0);
            }

            SetVariables(file, variables);
        }

        if ((bool)file.IsLocked)
        {
            file.UnlockFile(0, comment, 0);
        }

        return (string?)null;
    });

    public void Dispose()
    {
        _queue.CompleteAdding();
        if (_thread.Join(TimeSpan.FromSeconds(3)))
        {
            _queue.Dispose();
        }
    }

    private VaultStatus ConnectOnThread(string vaultName)
    {
        var type = Type.GetTypeFromProgID(ProgId)
            ?? throw new VaultException("SOLIDWORKS PDM is not installed on this computer (its vault component was not found).");
        if (_vault is null || !string.Equals(_name, vaultName, StringComparison.OrdinalIgnoreCase))
        {
            _vault = Activator.CreateInstance(type);
            _name = null;
        }

        if (!(bool)_vault!.IsLoggedIn)
        {
            _vault.LoginAuto(vaultName, 0);
        }

        if (!(bool)_vault.IsLoggedIn)
        {
            throw new VaultException($"Could not log in to the vault '{vaultName}'.");
        }

        _name = vaultName;
        return new VaultStatus(true, $"Logged in to {vaultName}.", vaultName, (string)_vault.RootFolderPath);
    }

    private VaultFileInfo InspectOnThread(string path)
    {
        var (file, _) = Find(path);
        if (file is null)
        {
            return VaultFileInfo.NotInVault;
        }

        string? by = null;
        var here = false;
        if ((bool)file.IsLocked)
        {
            by = Text(() => file.LockedByUser.Name) ?? "someone";
            here = string.Equals(Text(() => file.LockedOnComputer), Environment.MachineName, StringComparison.OrdinalIgnoreCase);
        }

        return new VaultFileInfo(true, by, here, Text(() => file.CurrentState.Name), Text(() => file.CurrentRevision));
    }

    /// <summary>The vault's file and its folder for a local path, or nulls when the vault doesn't have it.</summary>
    private (dynamic? File, dynamic? Folder) Find(string path)
    {
        var vault = Connected();
        object? folder = null;
        try
        {
            dynamic? file = vault.GetFileFromPath(path, out folder);
            return file is null ? (null, null) : (file, folder);
        }
        catch (COMException)
        {
            return (null, null); // not in the vault
        }
    }

    /// <summary>The vault's folder for a local folder; folders that are missing are made.</summary>
    private dynamic EnsureFolder(string directory)
    {
        var vault = Connected();
        try
        {
            return vault.GetFolderFromPath(directory);
        }
        catch (COMException)
        {
            if (Path.GetDirectoryName(directory) is not { Length: > 0 } parent
                || string.Equals(Path.TrimEndingDirectorySeparator(directory), Path.TrimEndingDirectorySeparator((string)vault.RootFolderPath), StringComparison.OrdinalIgnoreCase))
            {
                throw new VaultException($"{directory} is not a folder of the vault.");
            }

            return EnsureFolder(parent).AddFolder(0, Path.GetFileName(directory));
        }
    }

    /// <summary>Sets card variables on a file that is checked out and commits them (they go in with the check-in).</summary>
    private static void SetVariables(dynamic file, IReadOnlyDictionary<string, string> variables)
    {
        dynamic card = file.GetEnumeratorVariable(string.Empty);
        foreach (var (name, value) in variables)
        {
            card.SetVar(name, "@", value);
        }

        card.CloseFile(true);
    }

    private dynamic Connected() =>
        _vault ?? throw new VaultException("Not logged in to the vault: test the connection in the PDM menu.");

    private static string? Text(Func<dynamic> read)
    {
        try
        {
            return read() as string;
        }
        catch (Exception ex) when (ex is COMException or RuntimeBinderException or NullReferenceException)
        {
            return null;
        }
    }

    /// <summary>Runs one vault call on the PDM thread, turning what PDM throws into a <see cref="VaultException"/>.</summary>
    private T Run<T>(string what, Func<T> call)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(() =>
        {
            try
            {
                done.SetResult(call());
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        });

        try
        {
            if (!done.Task.Wait(Timeout))
            {
                throw new VaultException($"The vault did not answer in {Timeout.TotalMinutes:0} minutes ({what}). It may be showing a message.");
            }

            return done.Task.Result;
        }
        catch (AggregateException ex) when (ex.InnerException is { } inner)
        {
            throw inner switch
            {
                VaultException v => v,
                COMException c => new VaultException($"Could not {what}: {c.Message}", c),
                RuntimeBinderException b => new VaultException($"Could not {what}: this version of PDM does not answer as expected ({b.Message}).", b),
                InvalidCastException i => new VaultException($"Could not {what}: PDM gave an unexpected kind of answer ({i.Message}).", i),
                _ => inner,
            };
        }
    }
}
