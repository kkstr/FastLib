using FastenerStudio.Core.Batch;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Pdm;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.App;

/// <summary>What the fastener and profile endpoints share.</summary>
internal static class ApiSupport
{
    /// <summary>A full folder path as typed or pasted (quotes and all), or null.</summary>
    public static string? CleanFolder(string? text)
    {
        var folder = text?.Trim().Trim('"') ?? "";
        return folder.Length > 0 && Path.IsPathFullyQualified(folder) ? folder : null;
    }

    public static IResult CadProblem(CadException ex) => Results.Problem(
        title: string.IsNullOrEmpty(ex.Step) ? "CAD operation failed" : $"CAD operation failed at: {ex.Step}",
        detail: ex.Message,
        statusCode: StatusCodes.Status502BadGateway);

    /// <summary>
    /// Builds a recipe in the chosen CAD system and answers with what the page shows: the new document, its file
    /// name, the geometry check, the warnings (which <paramref name="warnings"/> may add to) and the feature tree.
    /// </summary>
    public static async Task<IResult> BuildPart(CadWorker cad, PartRecipe recipe,
        Func<IReadOnlyList<string>, IReadOnlyList<string>>? warnings = null)
    {
        try
        {
            var result = await cad.Invoke(a => a.Build(recipe));
            BuiltParts.Remember(result.DocumentTitle, recipe);
            var checks = recipe.Expected is not null && result.Measured is not null
                ? GeometryCheck.Compare(recipe.Expected, result.Measured)
                : [];
            return Results.Ok(new
            {
                document = result.DocumentTitle,
                fileName = recipe.FileStem is { Length: > 0 } stem ? stem + cad.PartExtension : null,
                checks,
                warnings = warnings is null ? result.Warnings : warnings(result.Warnings),
                measuredVolumeMm3 = result.Measured?.VolumeMm3,
                featureTree = result.FeatureTree,
            });
        }
        catch (CadException ex)
        {
            return CadProblem(ex);
        }
    }

    /// <summary>The items with the extension of the CAD system that will save them.</summary>
    public static IReadOnlyList<BatchItem> ForCad(IReadOnlyList<BatchItem> items, CadWorker cad) =>
        [.. items.Select(i => i.WithExtension(cad.PartExtension))];

    /// <summary>What a batch plan answers: counts, the invalid ones, the folder's state and, in PDM mode, what the vault would do.</summary>
    public static IResult Plan(IReadOnlyList<BatchItem> items, string? folder, PdmService pdm)
    {
        // A folder of the vault is made when the batch starts
        var usable = folder is not null && (Directory.Exists(folder) || pdm.Enabled);
        object? vault = null;
        PdmPlan? vaultPlan = null;
        if (usable && pdm.Enabled)
        {
            var session = pdm.Session(out var problem);
            try
            {
                vaultPlan = session?.Plan(items, folder!);
                vault = vaultPlan is null ? new { problem } : new { plan = vaultPlan };
            }
            catch (VaultException ex)
            {
                vault = new { problem = ex.Message };
            }
        }

        var state = usable ? BatchPlanner.Inspect(items, folder!) : null;
        if (state is not null && pdm.Enabled)
        {
            // Read-only only means checked in here. What the vault won't let go of is in its own plan.
            state = state with { Replaceable = state.Replaceable + state.ReadOnly, ReadOnly = 0 };
            if (vaultPlan is not null)
            {
                // What the vault has is there already, also in another folder or not downloaded yet
                state = new BatchFolderState(state.New - vaultPlan.NotHere - vaultPlan.NotHereLeftAlone,
                    state.Replaceable + vaultPlan.NotHere, vaultPlan.NotHereLeftAlone);
            }
        }

        var earlier = usable ? BatchPlanner.Earlier(items, folder!) : [];

        return Results.Ok(new
        {
            total = items.Count,
            valid = items.Count(i => i.IsValid),
            invalid = items.Where(i => !i.IsValid).Select(i => new { i.Label, message = string.Join(" ", i.Problems) }),
            folder = state,
            vault,
            earlier = earlier.Count == 0 ? null : new { earlier.Count, Example = earlier[0] },
        });
    }

    /// <returns>Whether the batch started, and otherwise why not.</returns>
    public static async Task<(bool Started, IResult? Problem)> StartBatch(CadWorker cad, BatchService batch, PdmService pdm,
        IReadOnlyList<BatchItem> items, string? folder, bool replaceExisting)
    {
        if (folder is null || (!Directory.Exists(folder) && !pdm.Enabled))
        {
            return (false, Results.ValidationProblem(new Dictionary<string, string[]> { ["folder"] = ["Enter the full path of an existing folder, e.g. C:\\Fasteners"] }));
        }

        if (items.Count == 0)
        {
            return (false, Results.ValidationProblem(new Dictionary<string, string[]> { ["batch"] = ["There is nothing to build."] }));
        }

        var status = await cad.Invoke(a => a.GetStatus());
        if (!status.IsConnected)
        {
            return (false, Results.Problem(title: "Not connected", detail: status.Message, statusCode: StatusCodes.Status409Conflict));
        }

        var session = pdm.Session(out var pdmProblem);
        if (pdmProblem is not null)
        {
            return (false, Results.Problem(title: "PDM mode can't be used", detail: pdmProblem, statusCode: StatusCodes.Status409Conflict));
        }

        if (session is not null && !session.IsInsideVault(Path.Combine(folder, "x")))
        {
            return (false, Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["folder"] = [$"PDM mode is on: choose a folder inside the vault ({session.Config.VaultRoot})."],
            }));
        }

        if (session is not null)
        {
            Directory.CreateDirectory(folder);
        }

        return batch.TryStart(new BatchJob(items, folder, replaceExisting, session), cad)
            ? (true, null)
            : (false, Results.Problem(title: "A batch is already running", statusCode: StatusCodes.Status409Conflict));
    }
}

/// <summary>The recipes of the parts built lately, by document title, so saving one can fill its vault card.</summary>
internal static class BuiltParts
{
    private const int Keep = 50;
    private static readonly Lock Gate = new();
    private static readonly List<(string Title, PartRecipe Recipe)> Recent = [];

    public static void Remember(string title, PartRecipe recipe)
    {
        lock (Gate)
        {
            Recent.RemoveAll(r => r.Title == title);
            Recent.Add((title, recipe));
            if (Recent.Count > Keep)
            {
                Recent.RemoveAt(0);
            }
        }
    }

    public static PartRecipe? Find(string? title)
    {
        lock (Gate)
        {
            return Recent.FirstOrDefault(r => r.Title == title).Recipe;
        }
    }
}
