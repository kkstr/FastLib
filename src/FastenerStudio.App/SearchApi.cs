using FastenerStudio.Core.Search;

namespace FastenerStudio.App;

/// <summary>The search box at the top right: finds a part type, with its size, in any family.</summary>
internal static class SearchApi
{
    public static void MapSearch(this RouteGroupBuilder api) =>
        api.MapGet("/search", (string? q) => PartSearch.Find(q));
}
