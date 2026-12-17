using System.Globalization;
using FastenerStudio.Core.Bearings;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Drawing;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.App;

/// <summary>The SKF and NSK bearing pages. Every value the UI shows comes from the core.</summary>
internal static class BearingApi
{
    // A bearing's tables are filled from its line in its supplier's catalogue, where that has one of that very name
    private static DrawingSheet Drawing(BearingEvaluation e, CatalogueStore catalogue)
    {
        var held = catalogue.Index(e.Supplier);
        return BearingDrawingSheet.Build(e, held?.Named(e.Designation, e.Bore, e.Outside, e.Width), held is not null);
    }

    public static void MapBearings(this RouteGroupBuilder api)
    {
        api.MapGet("/bearings/{supplierId}", (string supplierId) =>
            BearingSupplier.Find(supplierId) is { } supplier
                ? Results.Ok(Page(supplier))
                : Results.NotFound());

        api.MapPost("/bearings/evaluate", (BearingRequest request, CadWorker cad) =>
            Results.Ok(Summary(BearingEvaluator.Evaluate(request), cad.PartExtension)));

        api.MapPost("/bearings/check", (BearingRequest request, CadWorker cad, CatalogueStore catalogue) =>
        {
            var evaluation = BearingEvaluator.Evaluate(request);
            return new { evaluation = Summary(evaluation, cad.PartExtension), sheet = evaluation.IsValid ? Drawing(evaluation, catalogue) : null };
        });

        api.MapPost("/bearings/drawing", (BearingRequest request, CatalogueStore catalogue) =>
        {
            var evaluation = BearingEvaluator.Evaluate(request);
            return evaluation.IsValid ? Results.Ok(Drawing(evaluation, catalogue)) : Invalid(evaluation);
        });

        api.MapPost("/bearings/build", async (BearingRequest request, CadWorker cad) =>
        {
            var evaluation = BearingEvaluator.Evaluate(request);
            if (!evaluation.IsValid)
            {
                return Invalid(evaluation);
            }

            var recipe = BearingRecipe.Build(evaluation, cad.SupportsBearingInternals);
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
                    warnings = evaluation.Internals && !cad.SupportsBearingInternals
                        ? [.. result.Warnings, $"Balls or rollers and the cage can’t be built in {cad.AdapterName} yet: rings and seals only."]
                        : result.Warnings,
                    featureTree = result.FeatureTree,
                });
            }
            catch (CadException ex)
            {
                return ApiSupport.CadProblem(ex);
            }
        });

        api.MapPost("/bearings/batch/plan", (BearingPlanRequest request, CadWorker cad) =>
        {
            var items = ApiSupport.ForCad(BearingBatchPlanner.Plan(request.Batch, cad.SupportsBearingInternals), cad);
            var folder = ApiSupport.CleanFolder(request.Folder);
            var state = folder is not null && Directory.Exists(folder) ? Core.Batch.BatchPlanner.Inspect(items, folder) : null;
            return Results.Ok(new
            {
                total = items.Count,
                valid = items.Count(i => i.IsValid),
                invalid = items.Where(i => !i.IsValid)
                    .Select(i => new { i.Label, message = string.Join(" ", i.Problems) }),
                folder = state,
            });
        });

        api.MapPost("/bearings/batch/start", async (BearingStartRequest request, CadWorker cad, BatchService batch,
            UserSettingsStore store) =>
        {
            var folder = ApiSupport.CleanFolder(request.Folder);
            var items = ApiSupport.ForCad(BearingBatchPlanner.Plan(request.Batch, cad.SupportsBearingInternals), cad);
            var (started, problem) = await ApiSupport.StartBatch(cad, batch, items, folder, request.ReplaceExisting);
            if (started)
            {
                store.Save(store.Load() with { BearingFolder = folder });
            }

            return problem ?? Results.Ok(new { progress = batch.Progress });
        });
    }

    private static IResult Invalid(BearingEvaluation evaluation) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { ["bearing"] = [.. evaluation.Problems] });

    /// <summary>Everything a supplier's page needs to fill its lists.</summary>
    private static object Page(BearingSupplier supplier) => new
    {
        supplier.Id,
        supplier.Name,
        Types = BearingData.Types.Select(type => new
        {
            type.Id,
            type.Label,
            type.ShortName,
            type.Standard,
            Closures = supplier.ClosuresFor(type).Select(c => new { c.Id, c.Label }),
            Series = type.Series.Select(series => new
            {
                series.Key,
                series.Label,
                Sizes = series.Sizes.Select(size => new
                {
                    size.BoreCode,
                    Label = string.Create(CultureInfo.InvariantCulture,
                        $"{size.BoreCode:00}: {size.Bore} x {size.Outside} x {size.Width}"),
                }),
            }),
        }),
    };

    private static object Summary(BearingEvaluation e, string extension) => new
    {
        valid = e.IsValid,
        e.Problems,
        e.Deviations,
        e.Designation,
        e.Standard,
        fileName = e.FileStem.Length > 0 ? e.FileStem + extension : "",
        e.Description,
        e.Material,
        e.Bore,
        e.Outside,
        e.Width,
        e.CornerRadius,
        Properties = e.Properties.Select(p => new { name = p.Key, value = p.Value }),
    };
}

internal sealed record BearingPlanRequest(BearingBatchRequest Batch, string? Folder = null);

internal sealed record BearingStartRequest(BearingBatchRequest Batch, string? Folder, bool ReplaceExisting = false);
