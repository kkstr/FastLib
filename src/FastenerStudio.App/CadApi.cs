using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Pdm;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.App;

/// <summary>The CAD system itself: its status, connecting, the test cylinder, the systems there are, materials, and saving.</summary>
internal static class CadApi
{
    public static void MapCad(this RouteGroupBuilder api)
    {
        api.MapGet("/cad/status", async (CadWorker cad) =>
        {
            try
            {
                return Results.Ok(await cad.Status());
            }
            catch (CadException ex)
            {
                return ApiSupport.CadProblem(ex);
            }
        });

        api.MapPost("/cad/connect", (CadWorker cad) => CadCall(cad, a => a.Connect()));

        api.MapPost("/cad/test-cylinder", async (CylinderRequest request, CadWorker cad) =>
        {
            var errors = TestParts.ValidateCylinder(request.DiameterMm, request.LengthMm);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["cylinder"] = [.. errors] });
            }

            var recipe = TestParts.Cylinder(request.DiameterMm, request.LengthMm);
            return await ApiSupport.BuildPart(cad, recipe);
        });

        // The CAD systems there are adapters for.
        api.MapGet("/cad/systems", (CadRouter cads) => cads.Systems.Select(c => new
        {
            c.Id,
            Name = c.AdapterName,
            c.PartExtension,
            Profiles = c.SupportsProfiles,
            ModelledThreads = c.SupportsModelledThreads,
            AssemblyScan = c.SupportsAssemblyScan,
            BearingInternals = c.SupportsBearingInternals,
            GearTeeth = c.SupportsGearTeeth,
            Macros = c.SupportsMacros,
        }));

        // Materials from the chosen CAD system's library, under its names
        api.MapGet("/cad/materials", async (CadWorker cad) => Results.Ok(await cad.Invoke(a => a.Materials())));

        // Never saves on its own: only this explicit call saves, and it asks before overwriting.
        api.MapPost("/cad/save", async (SaveRequest request, CadWorker cad, PdmService pdm, UserSettingsStore store) =>
        {
            var fileName = request.FileName?.Trim() ?? "";
            if (fileName.Length == 0 || Path.GetFileName(fileName) != fileName || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || !fileName.EndsWith(cad.PartExtension, StringComparison.OrdinalIgnoreCase))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["fileName"] = ["Not a valid part file name."] });
            }

            var folder = ApiSupport.CleanFolder(request.Folder);
            if (folder is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["folder"] = ["Enter the full path of an existing folder, e.g. C:\\Fasteners"] });
            }

            var path = Path.Combine(folder, fileName);
            // PDM mode on (and not unticked in the Save box): the file goes through the vault.
            PdmSession? session = null;
            if (request.CheckIn != false)
            {
                session = pdm.Session(out var pdmProblem);
                if (pdmProblem is not null)
                {
                    return Results.Ok(new CadSaveResult(CadSaveStatus.Failed, pdmProblem));
                }
            }

            var vaultFile = session?.Begin(path);
            if (vaultFile?.Blocked is { } blocked)
            {
                return Results.Ok(new CadSaveResult(CadSaveStatus.ReadOnly, blocked));
            }

            if (vaultFile is { Info.InVault: true } && !request.Overwrite)
            {
                return Results.Ok(new CadSaveResult(CadSaveStatus.Exists, $"{fileName} is already in the vault. Replace it to check it out and check the new one in."));
            }

            CadSaveResult result;
            try
            {
                vaultFile?.BeforeSave();
                result = await cad.Invoke(a => a.Save(request.DocumentTitle, path, request.Overwrite));
            }
            catch (VaultException ex)
            {
                return Results.Ok(new CadSaveResult(CadSaveStatus.Failed, $"Vault: {ex.Message}"));
            }
            catch
            {
                vaultFile?.Rollback();
                throw;
            }

            if (result.Status != CadSaveStatus.Saved)
            {
                vaultFile?.Rollback();
            }

            if (result.Status == CadSaveStatus.Saved)
            {
                await cad.RefreshLibraries();
                if (vaultFile is not null)
                {
                    try
                    {
                        vaultFile.Commit(BuiltParts.Find(request.DocumentTitle));
                        result = result with { Message = $"{result.Message} Checked in to the vault." };
                    }
                    catch (VaultException ex)
                    {
                        result = result with { Message = $"{result.Message} But the vault check-in failed: {ex.Message} The file is left checked out." };
                    }
                }

                var settings = store.Load();
                store.Save(request.Bearing ? settings with { BearingFolder = folder } : settings with { OutputFolder = folder });
            }

            return Results.Ok(result);
        });
    }

    private static async Task<IResult> CadCall<T>(CadWorker cad, Func<ICadAdapter, T> call)
    {
        try
        {
            return Results.Ok(await cad.Invoke(call));
        }
        catch (CadException ex)
        {
            return ApiSupport.CadProblem(ex);
        }
    }
}

internal sealed record CylinderRequest(double DiameterMm, double LengthMm);

internal sealed record SaveRequest(string DocumentTitle, string? Folder, string? FileName, bool Overwrite = false,
    bool Bearing = false, bool? CheckIn = null);
