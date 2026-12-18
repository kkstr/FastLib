using FastenerStudio.Core.Drawing;

namespace FastenerStudio.App;

/// <summary>Takes the sheet the page is showing and gives it back in another file format.</summary>
internal static class ExportApi
{
    private const int MaxPaths = 100_000;
    private const int MaxTexts = 20_000;

    public static void MapExport(this RouteGroupBuilder api) =>
        api.MapPost("/drawing/dxf", (DrawingSheet sheet) =>
        {
            if (sheet.Paths is null || sheet.Texts is null || sheet.Paths.Count > MaxPaths || sheet.Texts.Count > MaxTexts)
            {
                return Results.BadRequest(new { error = "That is not a drawing sheet." });
            }

            try
            {
                return Results.Text(DxfWriter.Write(sheet), "application/dxf");
            }
            catch (Exception e) when (e is InvalidOperationException or FormatException)
            {
                return Results.BadRequest(new { error = e.Message });
            }
        });
}
