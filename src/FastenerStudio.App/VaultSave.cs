using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Pdm;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.App;

/// <summary>Saves one built part, through the vault when PDM mode is on.</summary>
internal static class VaultSave
{
    /// <param name="checkIn">False when the page's tick is off: then it is saved as if there were no vault.</param>
    public static async Task<CadSaveResult> Run(CadWorker cad, PdmService pdm, bool checkIn, string documentTitle, string path, bool overwrite,
        PartRecipe? recipe)
    {
        PdmFile? vaultFile = null;
        try
        {
            if (checkIn)
            {
                var session = pdm.Session(out var problem);
                if (problem is not null)
                {
                    return new CadSaveResult(CadSaveStatus.Failed, problem);
                }

                vaultFile = session?.Begin(path);
            }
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

        CadSaveResult result;
        try
        {
            if (vaultFile is not null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            }

            vaultFile?.BeforeSave();
            result = await cad.Invoke(a => a.Save(documentTitle, path, overwrite));
        }
        catch (VaultException ex)
        {
            return new CadSaveResult(CadSaveStatus.Failed, $"Vault: {ex.Message}");
        }
        catch
        {
            vaultFile?.Rollback();
            throw;
        }

        if (result.Status != CadSaveStatus.Saved)
        {
            vaultFile?.Rollback();
            return result;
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
}
