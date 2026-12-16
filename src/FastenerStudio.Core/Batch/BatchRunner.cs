using FastenerStudio.Core.Cad;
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
    public static BatchItemResult Process(ICadAdapter cad, BatchItem item, string folder, bool replaceExisting)
    {
        ArgumentNullException.ThrowIfNull(cad);
        ArgumentNullException.ThrowIfNull(item);
        var path = PathFor(folder, item);
        var exists = item.FileName.Length > 0 && File.Exists(path);

        BatchItemResult Result(BatchOutcome outcome, string message = "", IReadOnlyList<string>? warnings = null) =>
            new(item.Label, outcome, message, warnings);

        if (exists && !replaceExisting)
        {
            return Result(BatchOutcome.SkippedExists);
        }

        if (!item.IsValid)
        {
            return Result(BatchOutcome.Invalid, string.Join(" ", item.Problems));
        }

        try
        {
            if (exists)
            {
                if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
                {
                    return Result(BatchOutcome.ReadOnly, "Read-only (checked in to a PDM vault?): left as it was.");
                }

                if (cad.IsOpen(path))
                {
                    return Result(BatchOutcome.InUse, $"The existing file is open in {cad.Name}: close it and run the batch again.");
                }
            }

            var recipe = item.CreateRecipe();
            var result = BuildAndSave(cad, recipe, path, replaceExisting, exists, Result);

            // Only once the new file is saved and closed
            if (item.TestMember && recipe.ExpectedSketch is { } sketch &&
                result.Outcome is BatchOutcome.Created or BatchOutcome.Replaced)
            {
                var check = cad.TestWeldmentProfile(path).Check(sketch);
                if (!check.Pass)
                {
                    return result with
                    {
                        Outcome = BatchOutcome.Failed,
                        Message = $"Saved, but failed the structural member test (expected {check.Expected}, got {check.Actual}).",
                    };
                }
            }

            return result;
        }
        catch (CadException ex)
        {
            var message = ex.Step.Length > 0 ? $"{ex.Step}: {ex.Message}" : ex.Message;
            return Result(BatchOutcome.Failed, message) with { ConnectionLost = !cad.GetStatus().IsConnected };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Result(BatchOutcome.Failed, ex.Message);
        }
    }

    /// <summary>Builds one document and closes it again, whatever happens.</summary>
    private static BatchItemResult BuildAndSave(ICadAdapter cad, PartRecipe recipe, string path, bool replaceExisting,
        bool exists, Func<BatchOutcome, string, IReadOnlyList<string>?, BatchItemResult> result)
    {
        string? document = null;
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

            var saved = cad.Save(document, path, replaceExisting);
            document = saved.DocumentTitle ?? document;
            return saved.Status switch
            {
                CadSaveStatus.Saved => result(exists ? BatchOutcome.Replaced : BatchOutcome.Created, "", built.Warnings),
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
