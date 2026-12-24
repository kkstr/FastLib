using System.Diagnostics;
using FastenerStudio.Core.Pdm;

namespace FastenerStudio.App;

/// <summary>PDM mode: testing the connection and looking at one file (both read-only).</summary>
internal static class PdmApi
{
    public static void MapPdm(this RouteGroupBuilder api)
    {
        api.MapGet("/pdm/status", (PdmService pdm) => new { enabled = pdm.Enabled });

        // Logs in with the saved settings and says how it went.
        api.MapPost("/pdm/test", (PdmService pdm) => Results.Ok(pdm.Test()));

        // Whether the vault has a part of this name already, wherever it is. Null when there is no such vault in use.
        api.MapPost("/pdm/find", (PdmNameRequest request, PdmService pdm) =>
        {
            if (pdm.PdmLite is not { } vault || !PlainName(request.Name))
            {
                return Results.Ok(new { found = (object?)null });
            }

            try
            {
                var info = vault.Inspect(Path.Combine(vault.Setup().Folder, request.Name!));
                return Results.Ok(new
                {
                    found = info.InVault ? new { name = info.VaultName, info.PartNumber, info.State, info.Folder, info.CheckedOutBy } : null,
                });
            }
            catch (VaultException)
            {
                return Results.Ok(new { found = (object?)null }); // the batch plan and the save say what is wrong
            }
        });

        // Opens the vault's part, the way a double click on it does.
        api.MapPost("/pdm/open", (PdmNameRequest request, PdmService pdm) =>
        {
            if (pdm.PdmLite is not { } vault || !PlainName(request.Name))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["That is not a file in the vault."] });
            }

            try
            {
                var path = vault.GetLatest(request.Name!);
                using var started = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                return Results.Ok(new { opened = path });
            }
            catch (Exception ex) when (ex is VaultException or System.ComponentModel.Win32Exception)
            {
                return Results.Problem(title: "The part can't be opened", detail: ex.Message, statusCode: StatusCodes.Status409Conflict);
            }
        });

        // Which properties of the parts made here the vault's data card shows.
        api.MapGet("/pdm/card", (PdmService pdm) => Card(pdm, _ => { }));

        // Makes the card variables that are missing. The server lets only an administrator do that.
        api.MapPost("/pdm/card", (PdmService pdm) => Card(pdm, vault =>
        {
            foreach (var line in CardFit.Lines(vault.Variables()).Where(l => l.Variable is null))
            {
                vault.AddVariable(line.Property);
            }
        }));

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

    private static bool PlainName(string? name) => !string.IsNullOrWhiteSpace(name) && Path.GetFileName(name) == name
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && Path.GetExtension(name).ToUpperInvariant() is ".SLDPRT" or ".SLDLFP";

    private static IResult Card(PdmService pdm, Action<PdmLiteVault> first)
    {
        if (pdm.PdmLite is not { } vault)
        {
            return Results.Ok(new { lines = Array.Empty<CardLine>() });
        }

        try
        {
            first(vault);
            return Results.Ok(new { lines = CardFit.Lines(vault.Variables()) });
        }
        catch (VaultException ex)
        {
            return Results.Problem(title: "The data card can't be used", detail: ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }
}

internal sealed record PdmNameRequest(string? Name);

internal sealed record PdmInspectRequest(string? Path);
