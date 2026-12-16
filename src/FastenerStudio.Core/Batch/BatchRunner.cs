using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Fasteners;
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
        return Path.Combine(folder, item.Evaluation.FileStem + ".SLDPRT");
    }

    /// <summary>Call on the CAD thread.</summary>
    public static BatchItemResult Process(ICadAdapter cad, BatchItem item, string folder, bool replaceExisting)
    {
        ArgumentNullException.ThrowIfNull(cad);
        ArgumentNullException.ThrowIfNull(item);
        var evaluation = item.Evaluation;
        var path = PathFor(folder, item);
        var exists = evaluation.FileStem.Length > 0 && File.Exists(path);

        BatchItemResult Result(BatchOutcome outcome, string message = "", IReadOnlyList<string>? warnings = null) =>
            new(item.Label, outcome, message, warnings);

        if (exists && !replaceExisting)
        {
            return Result(BatchOutcome.SkippedExists);
        }

        if (!evaluation.IsValid)
        {
            return Result(BatchOutcome.Invalid, string.Join(" ", evaluation.Problems));
        }

        string? document = null;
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
                    return Result(BatchOutcome.Failed, $"The existing file is open in {cad.Name}: close it and run the batch again.");
                }
            }

            var recipe = FastenerCatalog.BuildRecipe(evaluation);
            var built = cad.Build(recipe);
            document = built.DocumentTitle;
            if (GeometryProblem(recipe, built) is { } problem)
            {
                return Result(BatchOutcome.Failed, problem, built.Warnings);
            }

            var saved = cad.Save(document, path, replaceExisting);
            document = saved.DocumentTitle ?? document;
            return saved.Status switch
            {
                CadSaveStatus.Saved => Result(exists ? BatchOutcome.Replaced : BatchOutcome.Created, warnings: built.Warnings),
                CadSaveStatus.Exists => Result(BatchOutcome.SkippedExists, warnings: built.Warnings),
                CadSaveStatus.ReadOnly => Result(BatchOutcome.ReadOnly, saved.Message, built.Warnings),
                _ => Result(BatchOutcome.Failed, saved.Message, built.Warnings),
            };
        }
        catch (CadException ex)
        {
            document ??= ex.DocumentTitle;
            var message = ex.Step.Length > 0 ? $"{ex.Step}: {ex.Message}" : ex.Message;
            return Result(BatchOutcome.Failed, message) with { ConnectionLost = !cad.GetStatus().IsConnected };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Result(BatchOutcome.Failed, ex.Message);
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
        if (recipe.Expected is null)
        {
            return null;
        }

        if (built.Measured is null)
        {
            return "The part has no solid body. Not saved.";
        }

        var wrong = GeometryCheck.Compare(recipe.Expected, built.Measured).Where(c => !c.Pass)
            .Select(c => $"{c.Name} expected {c.Expected}, got {c.Actual}").ToList();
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
