using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using FastenerStudio.Cad.Inventor;
using FastenerStudio.Cad.SolidWorks;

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
            var state = catalogue.State();
            object Read(string look, string name, bool icons) => new { name, icons, colours = themes.Css(look) is not null };
            return new
            {
                version = Version(),
                runtime = RuntimeInformation.FrameworkDescription,
                windows = RuntimeInformation.OSDescription,
                settingsFolder = settings.Folder,
                catalogue = new { state.Count, state.Imported },
                installs = new[]
                {
                    Read("solidworks", "SOLIDWORKS", solidWorks.Png("STANDARD_SAVE") is not null),
                    Read("inventor", "Inventor", inventor.Icon("STANDARD_SAVE") is not null),
                    Read("nx", "NX", nx.Png("STANDARD_SAVE") is not null),
                },
            };
        });

        // Empty clears one; anything else must be a folder that exists.
        api.MapPost("/settings/folders", (FolderSettings request, UserSettingsStore store) =>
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

            var saved = store.Load() with { OutputFolder = parts, BatchFolder = batch, ProfileFolder = profiles, BearingFolder = bearings };
            store.Save(saved);
            return Results.Ok(saved);
        });

        // Only the program's own folders, chosen by name: the page never says which path to open.
        api.MapPost("/folders/open", (OpenFolderRequest request, UserSettingsStore store) =>
        {
            var settings = store.Load();
            var folder = request.Which switch
            {
                "data" => store.Folder,
                "parts" => settings.OutputFolder,
                "batch" => settings.BatchFolder,
                "profiles" => settings.ProfileFolder,
                "bearings" => settings.BearingFolder,
                _ => null,
            };
            if (request.Which == "data")
            {
                Directory.CreateDirectory(store.Folder);
            }

            if (folder is null || !Directory.Exists(folder))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["folder"] = ["That folder isn't set, or is no longer there."] });
            }

            Process.Start(new ProcessStartInfo(Path.GetFullPath(folder) + Path.DirectorySeparatorChar) { UseShellExecute = true })?.Dispose();
            return Results.Ok(new { opened = folder });
        });
    }
}

internal sealed record FolderSettings(string? OutputFolder, string? BatchFolder, string? ProfileFolder, string? BearingFolder);

internal sealed record OpenFolderRequest(string? Which);
