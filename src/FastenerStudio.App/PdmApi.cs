namespace FastenerStudio.App;

/// <summary>PDM mode: testing the connection and looking at one file (both read-only).</summary>
internal static class PdmApi
{
    public static void MapPdm(this RouteGroupBuilder api)
    {
        api.MapGet("/pdm/status", (PdmService pdm) => new { enabled = pdm.Enabled });

        // Logs in with the saved settings and says how it went.
        api.MapPost("/pdm/test", (PdmService pdm) => Results.Ok(pdm.Test()));

        // What the vault says about one file: for checking that the connection and the folder are right.
        api.MapPost("/pdm/inspect", (PdmInspectRequest request, PdmService pdm) =>
        {
            var path = ApiSupport.CleanFolder(request.Path);
            if (path is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["path"] = ["Enter the full path of a file in the vault."] });
            }

            var (info, message) = pdm.Inspect(path);
            return Results.Ok(new { info, message });
        });
    }
}

internal sealed record PdmInspectRequest(string? Path);
