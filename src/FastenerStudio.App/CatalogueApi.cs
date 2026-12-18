using FastenerStudio.Core.Bearings;
using FastenerStudio.Core.Bearings.Catalogue;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Drawing;
using Microsoft.AspNetCore.Http.Features;

namespace FastenerStudio.App;

/// <summary>
/// The search of the suppliers' catalogues: /skf/... and /nsk/... . A copy built without NSK's catalogue lists
/// NSK's standard ISO sizes instead, and a chosen one of those is drawn and built by the ordinary bearing
/// requests (<see cref="BearingApi"/>).
/// </summary>
internal static class CatalogueApi
{
    private const long LargestPdf = 200_000_000; // the catalogue is some 23 MB

    private static readonly string[] StandardNotes =
        ["Standard ISO sizes. This copy was built without NSK’s catalogue, so it has no load ratings, speeds or masses."];

    private static (CatalogueDetail Detail, CatalogueModel Model)? Model(
        CatalogueIndex? catalogue, int table, int row, int index, CatalogueOptions options) =>
        catalogue is not null && catalogue.Detail(table, row, index) is { } detail
        && CatalogueShape.Build(detail, catalogue.Basic(detail), options) is { } model
            ? (detail, model)
            : null;

    /// <summary>What the page shows for one bearing: kept, because working it out takes about a tenth of a second and
    /// the page asks for the bearings either side as well, so cycling down the list is instant.</summary>
    private sealed record ModelViewResult(string Stem, bool Envelope, IReadOnlyList<string> Notes, DrawingSheet Sheet);

    private const int KeptViews = 400;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, ModelViewResult> Views = new();

    private static ModelViewResult? ModelView(CatalogueIndex? catalogue, string supplier, int table, int row, int index, CatalogueOptions options)
    {
        // The index itself is part of the key, so a catalogue read again never answers from the old one
        var key = $"{supplier} {System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(catalogue)} {table} {row} {index} {options.Internals} {options.Seals}";
        if (Views.TryGetValue(key, out var kept))
        {
            return kept;
        }

        if (Model(catalogue, table, row, index, options) is not var (detail, model))
        {
            return null;
        }

        var view = new ModelViewResult(model.Recipe.FileStem ?? "", model.Envelope, model.Notes, CatalogueDrawingSheet.Build(detail, model));
        if (Views.Count >= KeptViews)
        {
            Views.Clear();
        }

        Views[key] = view;
        return view;
    }

    public static void MapCatalogue(this RouteGroupBuilder api)
    {
        var standard = new Lazy<StandardList>(() => new("nsk"));

        // The body is the PDF itself. The page it comes from is this program's own (checked for every POST).
        api.MapPost("/skf/catalogue", async (HttpContext context, CatalogueStore store) =>
        {
            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            {
                limit.MaxRequestBodySize = LargestPdf;
            }

            return await store.Import(context.Request.Body, context.RequestAborted) is { } problem
                ? Results.Problem(title: "Catalogue not read", detail: problem, statusCode: StatusCodes.Status400BadRequest)
                : Results.Ok(store.State("skf"));
        });

        api.MapGet("/{supplier:regex(^(skf|nsk)$)}/catalogue", (string supplier, CatalogueStore store) =>
            supplier == "nsk" && store.Index(supplier) is null
                ? new CatalogueState(true, standard.Value.Count, null, standard.Value.Chapters())
                : store.State(supplier));

        api.MapPost("/{supplier:regex(^(skf|nsk)$)}/search", (string supplier, CatalogueQuery query, CatalogueStore store) =>
            store.Index(supplier)?.Search(query)
            ?? (supplier == "nsk" ? standard.Value.Search(query) : new CatalogueMatches(0, [])));

        api.MapGet("/{supplier:regex(^(skf|nsk)$)}/bearings/{table:int}/{row:int}/{index:int}",
            (string supplier, int table, int row, int index, CatalogueStore store) =>
            {
                if (store.Index(supplier) is { } catalogue)
                {
                    return catalogue.Detail(table, row, index) is { } detail ? Results.Ok(detail) : Results.NotFound();
                }

                return supplier == "nsk" && standard.Value.Find(table, row, index) is var (found, request)
                    ? Results.Ok(new
                    {
                        found.Bearing,
                        found.Title,
                        found.Page,
                        found.Figures,
                        found.SameLine,
                        Request = request,
                        Notes = StandardNotes,
                    })
                    : Results.NotFound();
            });

        // What building it would make: the drawing, the file name and what the model leaves out.
        api.MapGet("/{supplier:regex(^(skf|nsk)$)}/bearings/{table:int}/{row:int}/{index:int}/model",
            (string supplier, int table, int row, int index, bool? internals, bool? seals, CatalogueStore store, CadWorker cad) =>
                ModelView(store.Index(supplier), supplier, table, row, index, new(internals == true, seals == true)) is not { } view
                    ? Results.NotFound()
                    : Results.Ok(new
                    {
                        fileName = view.Stem + cad.PartExtension,
                        view.Envelope,
                        view.Notes,
                        view.Sheet,
                    }));

        // Which of the open assembly's components are this supplier's bearings. Reads only.
        api.MapPost("/{supplier:regex(^(skf|nsk)$)}/scan", async (string supplier, CatalogueStore store, CadWorker cad) =>
        {
            var finder = store.Index(supplier) is { } catalogue ? new BearingIdentifier(catalogue)
                : supplier == "nsk" ? new BearingIdentifier(standard.Value.Items, "NSK")
                : null;
            if (finder is null)
            {
                return Results.Problem(title: "No catalogue", detail: "This copy was built without the SKF catalogue.",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            try
            {
                var scan = await cad.Invoke(a => a.ScanAssembly());
                return Results.Ok(finder.Identify(scan));
            }
            catch (CadException ex)
            {
                return ApiSupport.CadProblem(ex);
            }
        });

        api.MapPost("/{supplier:regex(^(skf|nsk)$)}/bearings/{table:int}/{row:int}/{index:int}/build",
            async (string supplier, int table, int row, int index, bool? internals, bool? seals, CatalogueStore store, CadWorker cad) =>
            {
                if (internals == true && !cad.SupportsBearingInternals)
                {
                    return Results.Problem(title: "Not available",
                        detail: $"Internal geometry can’t be built in {cad.AdapterName} yet.", statusCode: StatusCodes.Status400BadRequest);
                }

                if (Model(store.Index(supplier), table, row, index, new(internals == true, seals == true)) is not var (_, model))
                {
                    return Results.NotFound();
                }

                return await ApiSupport.BuildPart(cad, model.Recipe);
            });
    }
}
