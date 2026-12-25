
using FastenerStudio.Core.Pdm;

namespace FastenerStudio.App;

/// <summary>What the program remembers between runs.</summary>
internal static class SettingsApi
{
    public static void MapSettings(this RouteGroupBuilder api)
    {
        api.MapGet("/settings", (PdmService pdm) => pdm.ForPage());

        // The PDM mode and what it needs to know about the vault.
        api.MapPost("/settings/pdm", (PdmSettings request, PdmService service, CadRouter cads, UserSettingsStore store) => LibraryApi.Alone(async () =>
        {
            string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            var pdm = request with
            {
                VaultName = Clean(request.VaultName),
                VaultRoot = Clean(request.VaultRoot),
                LibraryFolder = Clean(request.LibraryFolder),
                CheckInComment = Clean(request.CheckInComment),
                PartNumberVariable = Clean(request.PartNumberVariable),
                DescriptionVariable = Clean(request.DescriptionVariable),
                MaterialVariable = Clean(request.MaterialVariable),
                StandardVariable = Clean(request.StandardVariable),
                StateStandard = Clean(request.StateStandard),
                StateCustom = Clean(request.StateCustom),
                System = request.System is PdmSettings.PdmLite or PdmSettings.SolidWorksPdm ? request.System : null,
            };
            string?[] texts =
            [
                pdm.VaultName, pdm.VaultRoot, pdm.LibraryFolder, pdm.CheckInComment, pdm.PartNumberVariable,
                pdm.DescriptionVariable, pdm.MaterialVariable, pdm.StandardVariable, pdm.StateStandard, pdm.StateCustom,
            ];
            if (texts.Any(t => t is not null && (t.Length > 260 || t.Any(char.IsControl))))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["pdm"] = ["A value is too long or has control characters."] });
            }

            try
            {
                var used = service.Use(pdm);
                // The owner's click on the switch, so SOLIDWORKS' lists go back with it
                var notes = service.PdmLite is null ? await LibraryApi.PutBackVaultAsync(cads.SolidWorks, store) : [];
                return Results.Ok(new { pdm = used, notes });
            }
            catch (VaultException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["pdm"] = [ex.Message] });
            }
        }));

        // How the page is dressed, remembered between runs. It says nothing about which CAD system builds.
        // Save each new part into its folder as soon as it is built (never replaces a file that is already there).
        api.MapPost("/settings/autosave", (AutoSaveRequest request, UserSettingsStore store) =>
        {
            store.Change(s => s with { AutoSave = request.Enabled });
            return Results.Ok(new { enabled = request.Enabled });
        });

        api.MapPost("/settings/look", (LookRequest request, UserSettingsStore store) =>
        {
            if (request.Look is not ("solidworks" or "inventor" or "nx"))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["look"] = ["Not a look of this page."] });
            }

            store.Change(s => s with { Look = request.Look });
            return Results.Ok(new { look = request.Look });
        });
    }
}

internal sealed record LookRequest(string? Look);

internal sealed record AutoSaveRequest(bool Enabled);
