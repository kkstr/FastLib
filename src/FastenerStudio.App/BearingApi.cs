using System.Globalization;
using FastenerStudio.Core.Bearings;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Drawing;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.App;

/// <summary>The SKF and NSK bearing pages. Every value the UI shows comes from the core or the owner's files.</summary>
internal static class BearingApi
{
    public static void MapBearings(this RouteGroupBuilder api)
    {
        api.MapGet("/bearings/{supplierId}", (string supplierId, BearingLibrary library) =>
            BearingSupplier.Find(supplierId) is { } supplier
                ? Results.Ok(Page(supplier, library))
                : Results.NotFound());

        api.MapPost("/bearings/{supplierId}/data-file", (string supplierId, BearingLibrary library) =>
        {
            if (BearingSupplier.Find(supplierId) is not { } supplier)
            {
                return Results.NotFound();
            }

            try
            {
                return Results.Ok(library.CreateTemplate(supplier));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Results.Problem(title: "Could not write the file", detail: ex.Message, statusCode: StatusCodes.Status500InternalServerError);
            }
        });

        api.MapPost("/bearings/evaluate", (BearingRequest request, BearingLibrary library, CadWorker cad) =>
            Results.Ok(Summary(Evaluate(request, library), cad.PartExtension)));

        api.MapPost("/bearings/check", (BearingRequest request, BearingLibrary library, CadWorker cad) =>
        {
            var evaluation = Evaluate(request, library);
            return new { evaluation = Summary(evaluation, cad.PartExtension), sheet = evaluation.IsValid ? BearingDrawingSheet.Build(evaluation) : null };
        });

        api.MapPost("/bearings/drawing", (BearingRequest request, BearingLibrary library) =>
        {
            var evaluation = Evaluate(request, library);
            return evaluation.IsValid ? Results.Ok(BearingDrawingSheet.Build(evaluation)) : Invalid(evaluation);
        });

        api.MapPost("/bearings/build", async (BearingRequest request, CadWorker cad, BearingLibrary library) =>
        {
            var evaluation = Evaluate(request, library);
            if (!evaluation.IsValid)
            {
                return Invalid(evaluation);
            }

            var recipe = BearingRecipe.Build(evaluation);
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

        api.MapPost("/bearings/batch/plan", (BearingPlanRequest request, BearingLibrary library, CadWorker cad) =>
        {
            var items = ApiSupport.ForCad(BearingBatchPlanner.Plan(request.Batch, library.Load(request.Batch.Supplier)), cad);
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
            BearingLibrary library, UserSettingsStore store) =>
        {
            var folder = ApiSupport.CleanFolder(request.Folder);
            var items = ApiSupport.ForCad(BearingBatchPlanner.Plan(request.Batch, library.Load(request.Batch.Supplier)), cad);
            var (started, problem) = await ApiSupport.StartBatch(cad, batch, items, folder, request.ReplaceExisting);
            if (started)
            {
                store.Save(store.Load() with { BearingFolder = folder });
            }

            return problem ?? Results.Ok(new { progress = batch.Progress });
        });
    }

    private static BearingEvaluation Evaluate(BearingRequest request, BearingLibrary library) =>
        BearingEvaluator.Evaluate(request, library.Load(request.Supplier));

    private static IResult Invalid(BearingEvaluation evaluation) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { ["bearing"] = [.. evaluation.Problems] });

    /// <summary>Everything a supplier's page needs to fill its lists.</summary>
    private static object Page(BearingSupplier supplier, BearingLibrary library) => new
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
        Data = library.State(supplier),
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
        e.IsCustom,
        e.Dimensions,
        e.Bore,
        e.Outside,
        e.Width,
        e.CornerRadius,
        Properties = e.Properties.Select(p => new { name = p.Key, value = p.Value }),
        e.Rating,
    };
}

internal sealed record BearingPlanRequest(BearingBatchRequest Batch, string? Folder = null);

internal sealed record BearingStartRequest(BearingBatchRequest Batch, string? Folder, bool ReplaceExisting = false);
