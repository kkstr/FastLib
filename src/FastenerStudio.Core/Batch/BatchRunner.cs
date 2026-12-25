using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Pdm;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Batch;

public enum BatchOutcome
{
    Created,
    Replaced,

    /// <summary>A file of that name exists and replacing wasn't asked for.</summary>
    SkippedExists,

    /// <summary>The existing file is read-only (checked in to PDM): never touched.</summary>
    ReadOnly,

    /// <summary>Not a valid size / length combination.</summary>
    Invalid,

    /// <summary>The existing file is open in the CAD system: left as it was.</summary>
    InUse,
    Failed,
}

/// <param name="Label">The part.</param>
/// <param name="Outcome">What happened.</param>
/// <param name="Message">Why, when it wasn't created.</param>
/// <param name="Warnings">From the build.</param>
/// <param name="ConnectionLost">The CAD system has gone: the rest of the batch can't run.</param>
public sealed record BatchItemResult(
    string Label,
    BatchOutcome Outcome,
    string Message = "",
    IReadOnlyList<string>? Warnings = null,
    bool ConnectionLost = false);

/// <summary>
/// Builds, checks, saves and closes one part of a batch (port of the macro's BuildAndSave). A part that
/// fails the geometry check is not saved: a library must not hold wrong parts.
/// </summary>
public static class BatchRunner
{
    public static string PathFor(string folder, BatchItem item)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(item);
        return Path.Combine(folder, item.SubFolder, item.FileName);
    }

    /// <summary>Call on the CAD thread.</summary>
    /// <param name="pdm">PDM mode: files in the vault are checked out to be replaced and checked in again, new ones
    /// are added, and files checked out by someone else are left alone. Null = no vault.</param>
    public static BatchItemResult Process(ICadAdapter cad, BatchItem item, string folder, bool replaceExisting,
        PdmSession? pdm = null)
    {
        ArgumentNullException.ThrowIfNull(cad);
        ArgumentNullException.ThrowIfNull(item);
        var path = PathFor(folder, item);

        BatchItemResult Result(BatchOutcome outcome, string message = "", IReadOnlyList<string>? warnings = null) =>
            new(item.Label, outcome, message, warnings);

        PdmFile? vaultFile = null;

        // Whatever didn't get as far as the check-in leaves the vault and its folder as they were
        BatchItemResult Undone(BatchItemResult result) =>
            vaultFile?.Rollback() is { } left ? result with { Message = $"{result.Message} {left}".TrimStart() } : result;

        if (pdm is not null && item.FileName.Length > 0 && item.IsValid)
        {
            try
            {
                vaultFile = pdm.Begin(path);
                path = vaultFile.Path; // the vault may have it in another folder
            }
            catch (VaultException ex)
            {
                return Result(BatchOutcome.Failed, $"Vault: {ex.Message}");
            }
        }

        var exists = item.FileName.Length > 0 && (File.Exists(path) || vaultFile?.Info.InVault == true);

        if (exists && !replaceExisting)
        {
            return Result(BatchOutcome.SkippedExists);
        }

        if (!item.IsValid)
        {
            return Result(BatchOutcome.Invalid, string.Join(" ", item.Problems));
        }

        if (vaultFile?.Blocked is { } blocked)
        {
            // What the vault won't let go of is left alone, however many in a row: only a wrong folder is a failure
            return Result(vaultFile.Info.InVault ? BatchOutcome.ReadOnly : BatchOutcome.Failed, blocked);
        }

        try
        {
            if (exists)
            {
                // In PDM mode a read-only file in the vault is only waiting to be checked out
                if (vaultFile is not { NeedsCheckOut: true } && File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
                {
                    return Result(BatchOutcome.ReadOnly, "Read-only (checked in to a PDM vault?): left as it was.");
                }

                if (cad.IsOpen(path))
                {
                    return Result(BatchOutcome.InUse, $"The existing file is open in {cad.Name}: close it and run the batch again.");
                }
            }

            var recipe = item.CreateRecipe();
            var testSketch = item.TestMember ? recipe.ExpectedSketch : null;
            var result = Undone(BuildAndSave(cad, recipe, path, replaceExisting, exists, Result, vaultFile, testSketch));

            // Only once the new file is saved and closed. For a vault it was done before the check-in.
            return vaultFile is null && testSketch is not null && result.Outcome is BatchOutcome.Created or BatchOutcome.Replaced
                && MemberProblem(cad, path, testSketch) is { } wrong
                ? result with { Outcome = BatchOutcome.Failed, Message = $"Saved, but {wrong}." }
                : result;
        }
        catch (CadException ex)
        {
            var message = ex.Step.Length > 0 ? $"{ex.Step}: {ex.Message}" : ex.Message;
            return Undone(Result(BatchOutcome.Failed, message)) with { ConnectionLost = !cad.GetStatus().IsConnected };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Undone(Result(BatchOutcome.Failed, ex.Message));
        }
        catch (VaultException ex)
        {
            return Undone(Result(BatchOutcome.Failed, $"Vault: {ex.Message}"));
        }
        finally
        {
            vaultFile?.Rollback();
        }
    }

    /// <summary>What the structural member test of a saved profile found wrong, or null.</summary>
    private static string? MemberProblem(ICadAdapter cad, string path, ExpectedSketch sketch)
    {
        var check = cad.TestWeldmentProfile(path).Check(sketch);
        return check.Pass ? null : $"failed the structural member test (expected {check.Expected}, got {check.Actual})";
    }

    /// <summary>Builds one document and closes it again, whatever happens.</summary>
    private static BatchItemResult BuildAndSave(ICadAdapter cad, PartRecipe recipe, string path, bool replaceExisting,
        bool exists, Func<BatchOutcome, string, IReadOnlyList<string>?, BatchItemResult> result, PdmFile? vaultFile, ExpectedSketch? testSketch)
    {
        string? document = null;
        var vaultSaid = "";
        try
        {
            var built = cad.Build(recipe);
            document = built.DocumentTitle;
            if (GeometryProblem(recipe, built) is { } problem)
            {
                return result(BatchOutcome.Failed, problem, built.Warnings);
            }

            if (Path.GetDirectoryName(path) is { Length: > 0 } target)
            {
                Directory.CreateDirectory(target);
            }

            vaultFile?.BeforeSave();
            var saved = cad.Save(document, path, replaceExisting);
            document = saved.DocumentTitle ?? document;
            if (saved.Status is not (CadSaveStatus.Saved or CadSaveStatus.Failed))
            {
                vaultFile?.Rollback(written: false);
            }
            else if (saved.Status == CadSaveStatus.Saved && vaultFile is not null)
            {
                if (testSketch is not null)
                {
                    // Before the check-in, so that the vault never gets one that doesn't work
                    TryClose(cad, document);
                    document = null;
                    if (MemberProblem(cad, path, testSketch) is { } wrong)
                    {
                        return result(BatchOutcome.Failed, $"Not kept, because it {wrong}.", built.Warnings);
                    }
                }

                try
                {
                    vaultSaid = vaultFile.Commit(recipe) ?? "";
                }
                catch (VaultException ex)
                {
                    if (vaultFile.Info.InVault)
                    {
                        return result(BatchOutcome.Failed, $"Saved, but the vault check-in failed: {ex.Message.TrimEnd('.')}. The file is left checked out.", built.Warnings);
                    }

                    // A new file left here would be skipped as already there by the next run, and never get into the vault
                    var gone = false;
                    if (!exists && vaultFile.LeavesNothingWhenAddingFails)
                    {
                        if (document is not null)
                        {
                            TryClose(cad, document);
                            document = null;
                        }

                        gone = TryDelete(path);
                    }

                    return result(BatchOutcome.Failed,
                        $"{(gone ? "Not kept, because" : "Saved, but")} it could not be added to the vault: {ex.Message}", built.Warnings);
                }
            }

            return saved.Status switch
            {
                CadSaveStatus.Saved => result(exists ? BatchOutcome.Replaced : BatchOutcome.Created, vaultSaid, built.Warnings),
                CadSaveStatus.Exists => result(BatchOutcome.SkippedExists, "", built.Warnings),
                CadSaveStatus.ReadOnly => result(BatchOutcome.ReadOnly, saved.Message, built.Warnings),
                _ => result(BatchOutcome.Failed, saved.Message, built.Warnings),
            };
        }
        catch (CadException ex)
        {
            document ??= ex.DocumentTitle;
            throw;
        }
        finally
        {
            if (document is not null)
            {
                TryClose(cad, document);
            }
        }
    }

    private static string? GeometryProblem(PartRecipe recipe, CadBuildResult built)
    {
        IReadOnlyList<CheckResult> checks;
        if (recipe.ExpectedSketch is { } sketch)
        {
            if (built.Sketch is null)
            {
                return "The part has no profile sketch. Not saved.";
            }

            checks = GeometryCheck.Compare(sketch, built.Sketch);
        }
        else if (recipe.Expected is null)
        {
            return null;
        }
        else if (built.Measured is null)
        {
            return "The part has no solid body. Not saved.";
        }
        else
        {
            checks = GeometryCheck.Compare(recipe.Expected, built.Measured);
        }

        var wrong = checks.Where(c => !c.Pass).Select(c => $"{c.Name} expected {c.Expected}, got {c.Actual}").ToList();
        return wrong.Count == 0 ? null : $"Geometry check failed ({string.Join("; ", wrong)}). Not saved.";
    }

    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void TryClose(ICadAdapter cad, string document)
    {
        try
        {
            cad.Close(document);
        }
        catch (CadException)
        {
            // A document left open is a nuisance, not a reason to change the result.
        }
    }
}
