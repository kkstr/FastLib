using FastenerStudio.Core.Batch;
using FastenerStudio.Core.Drawing;
using FastenerStudio.Core.Fasteners;

namespace FastenerStudio.App;

/// <summary>Fasteners and the batch library of one type: every value the UI shows comes from the core.</summary>
internal static class FastenerApi
{
    public static void MapFasteners(this RouteGroupBuilder api)
    {
        // ---- Fasteners: every value the UI shows comes from the core.

        api.MapGet("/fasteners/types", () => FastenerTypes.All.Select(t => new
        {
            t.Id,
            t.Label,
            t.Name,
            t.ShortName,
            t.Group,
            t.CoarseStandard,
            t.FineStandard,
            t.Grades,
            t.DefaultGrade,
            t.PartiallyThreaded,
            t.NeedsLength,
            t.HasThread,
            t.HardenedId,
            t.OptionFlags,
            Sizes = FastenerTypes.SizesFor(t).Select(s => s.Label),
        }));

        api.MapGet("/fasteners/{typeId}/{size}/options", (string typeId, string size) =>
            FastenerCatalog.Options(typeId, size) is { } options ? Results.Ok(options) : Results.NotFound());

        api.MapPost("/fasteners/evaluate", (FastenerRequest request, CadWorker cad) =>
            Results.Ok(Summary(FastenerCatalog.Evaluate(request), cad.PartExtension)));

        // The verdict and, when it can be made, the drawing: what the page asks on every change.
        api.MapPost("/fasteners/check", (FastenerRequest request, CadWorker cad) =>
        {
            var evaluation = FastenerCatalog.Evaluate(request);
            return new { evaluation = Summary(evaluation, cad.PartExtension), sheet = evaluation.IsValid ? FastenerDrawing.Build(evaluation) : null };
        });

        // The 2D drawing of the choice: no CAD system needed.
        api.MapPost("/fasteners/drawing", (FastenerRequest request) =>
        {
            var evaluation = FastenerCatalog.Evaluate(request);
            return evaluation.IsValid
                ? Results.Ok(FastenerDrawing.Build(evaluation))
                : Results.ValidationProblem(new Dictionary<string, string[]> { ["fastener"] = [.. evaluation.Problems] });
        });

        api.MapPost("/fasteners/build", async (FastenerRequest request, CadWorker cad) =>
        {
            var evaluation = FastenerCatalog.Evaluate(request);
            if (!evaluation.IsValid)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["fastener"] = [.. evaluation.Problems] });
            }

            var recipe = FastenerCatalog.BuildRecipe(evaluation);
            return await ApiSupport.BuildPart(cad, recipe);
        });

        // ---- Batch: a library of one type. The only call that saves many files, always started by the user.

        api.MapPost("/batch/plan", (BatchPlanRequest request, CadWorker cad) =>
        {
            var items = ApiSupport.ForCad(BatchPlanner.Plan(request.Batch), cad);
            var folder = ApiSupport.CleanFolder(request.Folder);
            var state = folder is not null && Directory.Exists(folder) ? BatchPlanner.Inspect(items, folder) : null;
            return Results.Ok(new
            {
                total = items.Count,
                valid = items.Count(i => i.IsValid),
                invalid = items.Where(i => !i.IsValid)
                    .Select(i => new { i.Label, message = string.Join(" ", i.Problems) }),
                folder = state,
            });
        });

        api.MapPost("/batch/start", async (BatchStartRequest request, CadWorker cad, BatchService batch, UserSettingsStore store) =>
        {
            var folder = ApiSupport.CleanFolder(request.Folder);
            var (started, problem) = await ApiSupport.StartBatch(cad, batch, ApiSupport.ForCad(BatchPlanner.Plan(request.Batch), cad), folder,
                request.ReplaceExisting);
            if (started)
            {
                store.Save(store.Load() with { BatchFolder = folder });
            }

            return problem ?? Results.Ok(new { progress = batch.Progress });
        });

        api.MapGet("/batch", (BatchService batch) => new { progress = batch.Progress });

        api.MapPost("/batch/cancel", (BatchService batch) =>
        {
            batch.Cancel();
            return new { progress = batch.Progress };
        });
    }

    private static object Summary(FastenerEvaluation e, string extension) => new
    {
        valid = e.IsValid,
        e.Problems,
        e.Deviations,
        e.Suggestion,
        e.Standard,
        fileName = e.IsValid || e.FileStem.Length > 0 ? e.FileStem + extension : "",
        e.Description,
        e.IsCustom,
        e.Dimensions,
        e.Properties,
        grade = e.Spec?.Grade,
        material = e.Spec?.Material,
        length = (e.Spec as ILengthSpec)?.Length,
        pitch = e.Spec?.Pitch,
    };
}

internal sealed record BatchPlanRequest(BatchRequest Batch, string? Folder = null);

internal sealed record BatchStartRequest(BatchRequest Batch, string? Folder, bool ReplaceExisting = false);
