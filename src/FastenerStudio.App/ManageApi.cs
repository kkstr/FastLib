using System.Reflection;
using System.Runtime.InteropServices;
using FastenerStudio.Cad.Inventor;
using FastenerStudio.Cad.SolidWorks;
using FastenerStudio.Core.Library;

namespace FastenerStudio.App;

/// <summary>The ribbon's Manage group: what the program finds on this computer, and the folders it saves to.</summary>
internal static class ManageApi
{
    /// <summary>"0.1.0+3ca3a136": the version and the commit it was built from.</summary>
    private static string? Version() =>
        typeof(ManageApi).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion is { } full
            ? full[..Math.Min(full.Length, full.IndexOf('+', StringComparison.Ordinal) + 9)]
            : null;

    public static void MapManage(this RouteGroupBuilder api)
    {
        api.MapGet("/manage", (UserSettingsStore settings, CatalogueStore catalogue, SolidWorksIcons solidWorks,
            InventorIcons inventor, NxIcons nx, CadThemes themes) =>
        {
            var (skf, nsk) = (catalogue.State("skf"), catalogue.State("nsk"));
            object Read(string look, string name, bool icons) => new { name, icons, colours = themes.Css(look) is not null };
            return new
            {
                version = Version(),
                runtime = RuntimeInformation.FrameworkDescription,
                windows = RuntimeInformation.OSDescription,
                settingsFolder = settings.Folder,
                catalogue = new { skf.Count, skf.Imported, nsk = nsk.Count },
                installs = new[]
                {
                    Read("solidworks", "SOLIDWORKS", solidWorks.Png("STANDARD_SAVE") is not null),
                    Read("inventor", "Inventor", inventor.Icon("STANDARD_SAVE") is not null),
                    Read("nx", "NX", nx.Png("STANDARD_SAVE") is not null),
                },
            };
        });

        // Empty clears one; anything else must be a folder that exists.
        api.MapPost("/settings/folders", (FolderSettings request, UserSettingsStore store, PdmService pdm) =>
        {
            var problems = new List<string>();
            string? Folder(string name, string? text)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    return null;
                }

                var folder = ApiSupport.CleanFolder(text);
                if (folder is null || !Directory.Exists(folder))
                {
                    problems.Add($"{name}: enter the full path of an existing folder.");
                }

                return folder;
            }

            var parts = Folder("Parts", request.OutputFolder);
            var batch = Folder("Batch libraries", request.BatchFolder);
            var profiles = Folder("Weldment profiles", request.ProfileFolder);
            var bearings = Folder("Bearings", request.BearingFolder);
            if (problems.Count > 0)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["folder"] = [.. problems] });
            }

            store.Change(s => s with { OutputFolder = parts, BatchFolder = batch, ProfileFolder = profiles, BearingFolder = bearings });
            return Results.Ok(pdm.ForPage());
        });

        // Choose one with Windows' picker, and remember it at once. Cancelled, nothing changes.
        api.MapPost("/folders/pick", async (OpenFolderRequest request, UserSettingsStore store, PdmService pdm) =>
        {
            var settings = store.Load();
            (string Title, string? Now, Func<UserSettings, string, UserSettings> Set)? which = request.Which switch
            {
                "parts" => ("Folder for parts", settings.OutputFolder, (s, f) => s with { OutputFolder = f }),
                "batch" => ("Folder for batch libraries", settings.BatchFolder, (s, f) => s with { BatchFolder = f }),
                "profiles" => ("Folder for weldment profiles", settings.ProfileFolder, (s, f) => s with { ProfileFolder = f }),
                "bearings" => ("Folder for bearings", settings.BearingFolder, (s, f) => s with { BearingFolder = f }),
                _ => null,
            };
            if (which is not { } chosen)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["folder"] = ["There is no such folder to choose."] });
            }

            if (FolderPicker.IsOpen)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["folder"] = ["A folder picker is already open: look for it behind this window."] });
            }

            if (await FolderPicker.Choose(chosen.Title, chosen.Now) is { } folder)
            {
                store.Change(s => chosen.Set(s, folder));
            }

            return Results.Ok(pdm.ForPage());
        });

        // Only the program's own folders, chosen by name: the page never says which path to open.
        api.MapPost("/folders/open", async (OpenFolderRequest request, CadRouter cads, UserSettingsStore store, PdmService pdm) =>
        {
            var settings = store.Load();
            var library = request.Which == "library" ? (await LibraryApi.WhereAsync(cads.SolidWorks, store, pdm)).Paths?.Root : null;
            var folder = request.Which switch
            {
                "data" => store.Folder,
                "library" => library,
                "parts" => settings.OutputFolder,
                "batch" => settings.BatchFolder,
                "profiles" when pdm.PdmLite is null => settings.ProfileFolder,
                "bearings" when pdm.PdmLite is null => settings.BearingFolder,
                _ => LibraryTab.Find(request.Which) is { } tab ? pdm.Library()?.For(tab) : null,
            };
            if (request.Which == "data")
            {
                Directory.CreateDirectory(store.Folder);
            }

            if (folder is null || !Directory.Exists(folder))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["folder"] = ["That folder isn't set, or is no longer there."] });
            }

            await FolderPicker.Open(folder);
            return Results.Ok(new { opened = folder });
        });
    }
}

internal sealed record FolderSettings(string? OutputFolder, string? BatchFolder, string? ProfileFolder, string? BearingFolder);

internal sealed record OpenFolderRequest(string? Which);
