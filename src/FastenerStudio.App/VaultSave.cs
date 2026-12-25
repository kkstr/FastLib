using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Pdm;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.App;

/// <summary>Saves one built part, through the vault when PDM mode is on.</summary>
internal static class VaultSave
{
    // One at a time through the vault: two saves of one part would undo each other's check-out
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <param name="checkIn">False when the page's tick is off: then it is only saved, but still never over the owner's own changes.</param>
    /// <param name="test">With a vault, tries the saved file before it is checked in, and says what is wrong with it or null.
    /// One that fails is closed and not kept.</param>
    public static async Task<CadSaveResult> Run(CadWorker cad, PdmService pdm, bool checkIn, string documentTitle, string path, bool overwrite,
        PartRecipe? recipe, Func<string, Task<string?>>? test = null)
    {
        if (!pdm.Enabled)
        {
            return await cad.Invoke(a => a.Save(documentTitle, path, overwrite));
        }

        await Gate.WaitAsync();
        try
        {
            return checkIn
                ? await Through(cad, pdm, documentTitle, path, overwrite, recipe, test)
                : await Beside(cad, pdm, documentTitle, path, overwrite);
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Saves without a check-in or a check-out.</summary>
    private static async Task<CadSaveResult> Beside(CadWorker cad, PdmService pdm, string documentTitle, string path, bool overwrite)
    {
        // A read-only file isn't replaced anyway, and a new one takes nothing away
        if (overwrite && File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReadOnly) == 0 && !PdmSession.IsLeftHere(path))
        {
            string? why;
            try
            {
                var session = pdm.Session(out why);
                why = why is null ? session?.WhyNotReplace(path) : NotAsked(path, why);
            }
            catch (VaultException ex)
            {
                why = NotAsked(path, ex.Message);
            }

            if (why is not null)
            {
                return new CadSaveResult(CadSaveStatus.ReadOnly, why);
            }
        }

        var result = await cad.Invoke(a => a.Save(documentTitle, path, overwrite));
        if (result.Status == CadSaveStatus.Saved)
        {
            PdmSession.LeaveHere(path); // this program's own, so that it may be replaced again
        }

        return result;
    }

    private static string NotAsked(string path, string why) =>
        $"{Path.GetFileName(path)} is there already, and the vault can't be asked whether it has changes of your own: left as it was. {why}";

    private static async Task<CadSaveResult> Through(CadWorker cad, PdmService pdm, string documentTitle, string path, bool overwrite,
        PartRecipe? recipe, Func<string, Task<string?>>? test)
    {
        PdmFile? vaultFile = null;
        try
        {
            var session = pdm.Session(out var problem);
            if (problem is not null)
            {
                return new CadSaveResult(CadSaveStatus.Failed, problem);
            }

            vaultFile = session?.Begin(path);
        }
        catch (VaultException ex)
        {
            return new CadSaveResult(CadSaveStatus.Failed, $"Vault: {ex.Message}");
        }

        if (vaultFile?.Blocked is { } blocked)
        {
            return new CadSaveResult(CadSaveStatus.ReadOnly, blocked);
        }

        if (vaultFile is { Info: { InVault: true } known } && !overwrite)
        {
            var where = string.Join(", as ", ((string?[])[known.Folder is { Length: > 0 } f ? $"in {f}" : null, known.PartNumber]).Where(t => !string.IsNullOrEmpty(t)));
            return new CadSaveResult(CadSaveStatus.Exists,
                $"{Path.GetFileName(path)} is already in the vault{(where.Length > 0 ? $", {where}" : "")}. Replacing it checks that one out and the new one in.");
        }

        path = vaultFile?.Path ?? path; // where the vault has it, which may be another folder

        string? toClose = null;
        async Task Close()
        {
            if (toClose is { } title)
            {
                toClose = null;
                await cad.Invoke(a =>
                {
                    a.Close(title);
                    return 0;
                });
            }
        }

        CadSaveResult result;
        try
        {
            if (vaultFile is not null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            }

            vaultFile?.BeforeSave();
            result = await cad.Invoke(a => a.Save(documentTitle, path, overwrite));
            if (result.Status == CadSaveStatus.Saved && vaultFile is not null && test is not null)
            {
                toClose = result.DocumentTitle ?? documentTitle; // an open file can't be taken away again
                if (await test(path) is { } wrong)
                {
                    await Close();
                    return new CadSaveResult(CadSaveStatus.Failed, With($"Not kept, and not in the vault, because it {wrong}.", vaultFile.Rollback()));
                }
            }
        }
        catch (VaultException ex)
        {
            return new CadSaveResult(CadSaveStatus.Failed, $"Vault: {ex.Message}");
        }
        catch (CadException ex) when (ex.InnerException is TimeoutException && vaultFile is not null)
        {
            // It may still save the part, so its check-out isn't given up under it
            throw new CadException(ex.Step, $"{ex.Message} {Path.GetFileName(path)} is not checked in, and may be left checked out.", ex.InnerException);
        }
        catch (CadException ex) when (vaultFile is not null)
        {
            try
            {
                await Close();
            }
            catch (CadException)
            {
                // What is left behind is said below
            }

            throw new CadException(ex.Step, With(ex.Message, vaultFile.Rollback()), ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new CadSaveResult(CadSaveStatus.Failed, With(ex.Message, vaultFile?.Rollback()));
        }

        if (result.Status != CadSaveStatus.Saved)
        {
            return result with { Message = With(result.Message, vaultFile?.Rollback(written: result.Status == CadSaveStatus.Failed)) };
        }

        if (vaultFile is null)
        {
            return result;
        }

        try
        {
            // Not on the CAD thread: the check-in asks SOLIDWORKS itself, and may wait for it
            var said = await Task.Run(() => vaultFile.Commit(recipe));
            return result with { Message = $"{result.Message}. Checked in to the vault. {said}".TrimEnd() };
        }
        catch (VaultException ex)
        {
            return result with
            {
                CheckInFailed = true,
                Message = $"{result.Message}, but the vault check-in failed: {ex.Message.TrimEnd('.')}. " +
                    (vaultFile.Info.InVault ? "The file is left checked out." : "The file is in the vault's folder, but not in the vault."),
            };
        }
    }

    private static string With(string message, string? left) => left is null ? message : $"{message} {left}".TrimStart();
}
