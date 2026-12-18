using FastenerStudio.Cad.Inventor;
using FastenerStudio.Cad.SolidWorks;


namespace FastenerStudio.App;

/// <summary>The CAD systems' own artwork and colours, read from their installs on this computer.</summary>
internal static class ArtApi
{
    public static void MapArt(this RouteGroupBuilder api)
    {
        // The CAD systems' own icons, read from their installs on this computer (never shipped with the program).
        // Which icons follows the look of the page ("?look="), not the CAD system that builds. All are asked for by
        // their SOLIDWORKS names.
        api.MapGet("/icons/{name}", (string name, string? look, SolidWorksIcons solidWorks, InventorIcons inventor, NxIcons nx,
            HttpContext context) =>
        {
            var (bytes, type) = look switch
            {
                "nx" => (BakedArt.Read($"icons/nx/{name}.png") ?? nx.Png(name), "image/png"),
                "inventor" => (BakedArt.Read($"icons/inventor/{name}.ico") ?? inventor.Icon(name), "image/x-icon"),
                _ => (BakedArt.Read($"icons/solidworks/{name}.png") ?? solidWorks.Png(name), "image/png"),
            };
            if (bytes is null)
            {
                return Results.NotFound();
            }

            context.Response.Headers.CacheControl = "max-age=3600";
            return Results.Bytes(bytes, type);
        });

        // The chosen CAD system's logo, for the box on the drawing sheet
        api.MapGet("/cad/logo", (CadWorker cad, CadLogos logos, HttpContext context) =>
        {
            if ((BakedArt.Read($"sheet/{cad.Id}.png") ?? cad.Logo() ?? logos.Png(cad.Id)) is not { } png)
            {
                return Results.NotFound();
            }

            context.Response.Headers.CacheControl = "max-age=3600";
            return Results.Bytes(png, "image/png");
        });

        // Application icons by system, for the title bar in their looks
        api.MapGet("/cad/logo/{system}", (string system, CadLogos logos, HttpContext context) =>
        {
            if ((BakedArt.Read($"logos/{system}.png") ?? logos.Png(system)) is not { } png)
            {
                return Results.NotFound();
            }

            context.Response.Headers.CacheControl = "max-age=3600";
            return Results.Bytes(png, "image/png");
        });

        // The colours of a look's menus, as that CAD system's own theme has them
        api.MapGet("/theme/{look}", (string look, CadThemes themes) =>
            (BakedArt.Text($"themes/{look}.css") ?? themes.Css(look)) is { } css ? Results.Text(css, "text/css") : Results.NotFound());
    }
}

