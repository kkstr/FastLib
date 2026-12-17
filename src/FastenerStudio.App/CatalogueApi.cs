using FastenerStudio.Core.Bearings.Catalogue;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Drawing;
using FastenerStudio.Core.Recipes;
using Microsoft.AspNetCore.Http.Features;

namespace FastenerStudio.App;

/// <summary>The search of the owner's SKF catalogue.</summary>
internal static class CatalogueApi
{
    private const long LargestPdf = 200_000_000; // the catalogue is some 23 MB

    private static (CatalogueDetail Detail, CatalogueModel Model)? Model(
        CatalogueStore store, int table, int row, int index, CatalogueOptions options) =>
        store.Index() is { } catalogue && catalogue.Detail(table, row, index) is { } detail
        && CatalogueShape.Build(detail, catalogue.Basic(detail), options) is { } model
            ? (detail, model)
            : null;

    public static void MapCatalogue(this RouteGroupBuilder api)
    {
        api.MapGet("/skf/catalogue", (CatalogueStore store) => store.State());

        // The body is the PDF itself. The page it comes from is this program's own (checked for every POST).
        api.MapPost("/skf/catalogue", async (HttpContext context, CatalogueStore store) =>
        {
            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            {
                limit.MaxRequestBodySize = LargestPdf;
            }

            return await store.Import(context.Request.Body, context.RequestAborted) is { } problem
                ? Results.Problem(title: "Catalogue not read", detail: problem, statusCode: StatusCodes.Status400BadRequest)
                : Results.Ok(store.State());
        });

        api.MapPost("/skf/search", (CatalogueQuery query, CatalogueStore store) =>
            store.Index()?.Search(query) ?? new CatalogueMatches(0, []));

        api.MapGet("/skf/bearings/{table:int}/{row:int}/{index:int}", (int table, int row, int index, CatalogueStore store) =>
            store.Index()?.Detail(table, row, index) is { } detail ? Results.Ok(detail) : Results.NotFound());

        // What building it would make: the drawing, the file name and what the model leaves out.
        api.MapGet("/skf/bearings/{table:int}/{row:int}/{index:int}/model",
            (int table, int row, int index, bool? internals, bool? seals, CatalogueStore store, CadWorker cad) =>
                Model(store, table, row, index, new(internals == true, seals == true)) is not var (detail, model)
                    ? Results.NotFound()
                    : Results.Ok(new
                    {
                        fileName = model.Recipe.FileStem + cad.PartExtension,
                        model.Envelope,
                        model.Notes,
                        sheet = CatalogueDrawingSheet.Build(detail, model),
                    }));

        // Which of the open assembly's components are bearings in the catalogue. Reads only.
        api.MapPost("/skf/scan", async (CatalogueStore store, CadWorker cad) =>
        {
            if (store.Index() is not { } catalogue)
            {
                return Results.Problem(title: "No catalogue", detail: "This copy was built without the SKF catalogue.",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            try
            {
                var scan = await cad.Invoke(a => a.ScanAssembly());
                return Results.Ok(new BearingIdentifier(catalogue).Identify(scan));
            }
            catch (CadException ex)
            {
                return ApiSupport.CadProblem(ex);
            }
        });

        api.MapPost("/skf/bearings/{table:int}/{row:int}/{index:int}/build",
            async (int table, int row, int index, bool? internals, bool? seals, CatalogueStore store, CadWorker cad) =>
            {
                if (internals == true && !cad.SupportsBearingInternals)
                {
                    return Results.Problem(title: "Not available",
                        detail: $"Internal geometry can’t be built in {cad.AdapterName} yet.", statusCode: StatusCodes.Status400BadRequest);
                }

                if (Model(store, table, row, index, new(internals == true, seals == true)) is not var (_, model))
                {
                    return Results.NotFound();
                }

                try
                {
                    var result = await cad.Invoke(a => a.Build(model.Recipe));
                    var checks = model.Recipe.Expected is not null && result.Measured is not null
                        ? GeometryCheck.Compare(model.Recipe.Expected, result.Measured)
                        : [];
                    return Results.Ok(new
                    {
                        document = result.DocumentTitle,
                        fileName = model.Recipe.FileStem + cad.PartExtension,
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
    }
}
