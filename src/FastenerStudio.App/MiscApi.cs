using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Drawing;
using FastenerStudio.Core.Misc;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.App;

/// <summary>The Misc page: circlips, O-rings and shaft seals. Every value the UI shows comes from the core.</summary>
internal static class MiscApi
{
    public static void MapMisc(this RouteGroupBuilder api)
    {
        api.MapGet("/misc", () => Results.Ok(new
        {
            Types = MiscData.Types.Select(type => new
            {
                type.Id,
                type.Label,
                type.ShortName,
                type.Standard,
                type.Group,
                Materials = type.Materials.Select(m => new { m.Id, m.Label }),
                Sizes = type.Sizes.Select(s => new { s.Key, s.Label }),
            }),
        }));

        api.MapPost("/misc/check", (MiscRequest request, CadWorker cad) =>
        {
            var evaluation = MiscEvaluator.Evaluate(request);
            return new { evaluation = Summary(evaluation, cad.PartExtension), sheet = evaluation.IsValid ? MiscDrawingSheet.Build(evaluation) : null };
        });

        api.MapPost("/misc/build", async (MiscRequest request, CadWorker cad) =>
        {
            var evaluation = MiscEvaluator.Evaluate(request);
            if (!evaluation.IsValid)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["part"] = [.. evaluation.Problems] });
            }

            var recipe = MiscRecipe.Build(evaluation);
            try
            {
                var result = await cad.Invoke(a => a.Build(recipe));
                var checks = recipe.Expected is not null && result.Measured is not null
                    ? GeometryCheck.Compare(recipe.Expected, result.Measured)
                    : [];
                return Results.Ok(new
                {
                    document = result.DocumentTitle,
                    fileName = evaluation.FileStem + cad.PartExtension,
                    checks,
                    warnings = result.Warnings,
                    featureTree = result.FeatureTree,
                });
            }
            catch (CadException ex)
            {
                return ApiSupport.CadProblem(ex);
            }
        });

        api.MapPost("/misc/batch/plan", (MiscPlanRequest request, CadWorker cad) =>
        {
            var items = ApiSupport.ForCad(MiscBatchPlanner.Plan(request.Batch), cad);
            var folder = ApiSupport.CleanFolder(request.Folder);
            var state = folder is not null && Directory.Exists(folder) ? Core.Batch.BatchPlanner.Inspect(items, folder) : null;
            return Results.Ok(new
            {
                total = items.Count,
                valid = items.Count(i => i.IsValid),
                invalid = items.Where(i => !i.IsValid).Select(i => new { i.Label, message = string.Join(" ", i.Problems) }),
                folder = state,
            });
        });

        api.MapPost("/misc/batch/start", async (MiscStartRequest request, CadWorker cad, BatchService batch, UserSettingsStore store) =>
        {
            var folder = ApiSupport.CleanFolder(request.Folder);
            var items = ApiSupport.ForCad(MiscBatchPlanner.Plan(request.Batch), cad);
            var (started, problem) = await ApiSupport.StartBatch(cad, batch, items, folder, request.ReplaceExisting);
            if (started)
            {
                store.Save(store.Load() with { BatchFolder = folder });
            }

            return problem ?? Results.Ok(new { progress = batch.Progress });
        });
    }

    private static object Summary(MiscEvaluation e, string extension) => new
    {
        valid = e.IsValid,
        e.Problems,
        e.Deviations,
        e.Designation,
        e.Standard,
        fileName = e.FileStem.Length > 0 ? e.FileStem + extension : "",
        e.Description,
        material = e.MaterialLabel,
        cadMaterial = e.Material,
        e.IsCustom,
        e.Dimensions,
        e.Groove,
        Properties = e.Properties.Select(p => new { name = p.Key, value = p.Value }),
    };
}

internal sealed record MiscPlanRequest(MiscBatchRequest Batch, string? Folder = null);

internal sealed record MiscStartRequest(MiscBatchRequest Batch, string? Folder, bool ReplaceExisting = false);
