using FastenerStudio.Core.Bearings;
using FastenerStudio.Core.Bearings.Catalogue;

namespace FastenerStudio.App;

/// <summary>NSK's standard bearings, searched as the SKF catalogue is. The page draws and builds a chosen one
/// with the ordinary bearing requests (<see cref="BearingApi"/>).</summary>
internal static class StandardListApi
{
    private static readonly string[] Notes = ["Standard ISO sizes. NSK’s load ratings, speeds and masses aren’t in the program."];

    public static void MapStandardList(this RouteGroupBuilder api)
    {
        var nsk = new Lazy<StandardList>(() => new("nsk"));

        api.MapGet("/nsk/catalogue", () => new CatalogueState(true, nsk.Value.Count, null, nsk.Value.Chapters()));

        api.MapPost("/nsk/search", (CatalogueQuery query) => nsk.Value.Search(query));

        api.MapGet("/nsk/bearings/{table:int}/{row:int}/{index:int}", (int table, int row, int index) =>
            nsk.Value.Find(table, row, index) is not var (detail, request)
                ? Results.NotFound()
                : Results.Ok(new
                {
                    detail.Bearing,
                    detail.Title,
                    detail.Page,
                    detail.Figures,
                    detail.SameLine,
                    Request = request,
                    Notes,
                }));
    }
}
