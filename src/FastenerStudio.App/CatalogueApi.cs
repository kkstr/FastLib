using FastenerStudio.Core.Bearings.Catalogue;
using Microsoft.AspNetCore.Http.Features;

namespace FastenerStudio.App;

/// <summary>The search of the owner's SKF catalogue.</summary>
internal static class CatalogueApi
{
    private const long LargestPdf = 200_000_000; // the catalogue is some 23 MB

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
    }
}
