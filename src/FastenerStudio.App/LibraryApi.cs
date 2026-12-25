using System.Text.Json;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Library;

namespace FastenerStudio.App;

/// <summary>
/// "Auto configure": FastLib's own library folder (in the program's folder, or in the PDM vault when PDM mode is on),
/// added to SOLIDWORKS' Design Library and weldment profile locations without touching what is there, with the save
/// folders pointed at it. Everything changed is written to a backup first, so Revert puts it back, and keeps what was
/// added since. A backup that can't be read is never overwritten: it may be all there is of the owner's lists.
/// With PDMLite the vault's folders take the place of the others in those lists (owner, 2026-12-25: standard parts come
/// from the vault), except the ones that are ticked to stay. That has a backup of its own, put back when PDMLite is
/// switched off.
/// </summary>
internal static class LibraryApi
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    // Setting up, putting back and switching the vault are each several steps on the same lists and backups
    private static readonly SemaphoreSlim Gate = new(1, 1);

    internal static async Task<IResult> Alone(Func<Task<IResult>> work)
    {
        await Gate.WaitAsync();
        try
        {
            return await work();
        }
        catch (BackupException ex)
        {
            return Results.Problem(title: "The backup can't be read", detail: ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The backup is written before anything is changed, and the one that was there stays whole
            return Results.Problem(title: "Can't save", detail: ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
        finally
        {
            Gate.Release();
        }
    }

    public static void MapLibrary(this RouteGroupBuilder api)
    {
        api.MapGet("/library", async (CadRouter cads, UserSettingsStore store, PdmService pdm) =>
            Results.Ok(await StateAsync(cads.SolidWorks, store, pdm, [])));

        // Where the library goes when PDM mode is off: beside SOLIDWORKS' design library (the default), or next to the program.
        api.MapPost("/library/location", (LibraryLocationRequest request, CadRouter cads, UserSettingsStore store, PdmService pdm) => Alone(async () =>
        {
            if (LoadBackup(store) is not null)
            {
                return Results.Problem(title: "Put the library back first", detail: "Set up has been run: put back the SOLIDWORKS lists before choosing another place.", statusCode: StatusCodes.Status409Conflict);
            }

            store.Change(s => s with { LibraryInProgram = request.InProgram });
            return Results.Ok(await StateAsync(cads.SolidWorks, store, pdm, []));
        }));

        api.MapPost("/library/apply", (LibraryApplyRequest request, CadRouter cads, UserSettingsStore store, PdmService pdm) => Alone(async () =>
        {
            var cad = cads.SolidWorks;
            if (request.ExpectedInVault is { } expected && expected != pdm.Enabled)
            {
                return Results.Conflict(new
                {
                    error = $"The PDM setting was changed after this page was shown: the library would now go {(pdm.Enabled ? "into" : "outside")} the vault. Nothing was changed. Look again, then press Set up.",
                });
            }

            if (pdm.PdmLite is null && LoadVaultBackup(store) is not null)
            {
                return Results.Problem(title: "Put the library back first", detail: "SOLIDWORKS still has the vault's folders: put its lists back first.", statusCode: StatusCodes.Status409Conflict);
            }

            var notes = new List<string>();
            var (paths, _, problem) = await WhereAsync(cad, store, pdm);
            if (paths is null)
            {
                return Results.Problem(title: "Can't set up the library", detail: problem, statusCode: StatusCodes.Status409Conflict);
            }

            try
            {
                foreach (var folder in paths.All)
                {
                    Directory.CreateDirectory(folder);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Results.Problem(title: "Can't set up the library", statusCode: StatusCodes.Status409Conflict,
                    detail: $"The folder {paths.Root} can't be created ({ex.Message}). Choose a place you can write to: next to the program, or in the PDM vault.");
            }

            if (pdm.PdmLite is not null)
            {
                notes.AddRange(await UseVaultAsync(cad, store, paths, request.Keep));
                return Results.Ok(await StateAsync(cad, store, pdm, notes));
            }

            var backup = LoadBackup(store) ?? new LibraryBackup(paths.Root, [], []) { Added = [] };
            var settings = store.Load();

            // The save folders: only the first run remembers the originals.
            var now = new Dictionary<string, string?>
            {
                ["parts"] = settings.OutputFolder, ["batch"] = settings.BatchFolder,
                ["profiles"] = settings.ProfileFolder, ["bearings"] = settings.BearingFolder,
            };
            foreach (var (key, value) in now)
            {
                backup.SaveFolders.TryAdd(key, value);
            }

            // SOLIDWORKS: each list gets the library added at its end. Skipped, with a reason, if it can't be read.
            var changes = new List<FileLocationChange>();
            try
            {
                changes = [.. FileLocations.Plan(paths, await ReadLocations(cad))];
                foreach (var change in changes.Where(c => c.Changes))
                {
                    backup.Locations.TryAdd(change.Key, [.. change.Current]);
                    if (backup.Added is { } added)
                    {
                        added[change.Key] = [.. (added.GetValueOrDefault(change.Key) ?? []).Append(change.After[^1]).Distinct(StringComparer.OrdinalIgnoreCase)];
                    }
                }
            }
            catch (CadException ex)
            {
                notes.Add($"SOLIDWORKS paths not added: {ex.Message} Start SOLIDWORKS and press Set up again.");
            }

            SaveBackup(store, backup);
            store.Change(s => s with { OutputFolder = paths.Parts, BatchFolder = paths.Parts, ProfileFolder = paths.WeldmentProfiles, BearingFolder = paths.Bearings });
            foreach (var change in changes.Where(c => c.Changes))
            {
                try
                {
                    await cad.Invoke(a =>
                    {
                        a.SetFileLocation(change.Key, change.After);
                        return 0;
                    });
                    notes.Add($"{change.Label}: added {change.After[^1]}.");
                }
                catch (CadException ex)
                {
                    notes.Add($"{change.Label} not changed: {ex.Message}");
                }
            }

            return Results.Ok(await StateAsync(cad, store, pdm, notes));
        }));

        api.MapPost("/library/revert", (CadRouter cads, UserSettingsStore store, PdmService pdm) => Alone(async () =>
        {
            var cad = cads.SolidWorks;
            var notes = new List<string>();
            if (LoadVaultBackup(store) is not null)
            {
                notes.AddRange(await PutBackVaultAsync(cad, store));
                return Results.Ok(await StateAsync(cad, store, pdm, notes));
            }

            if (pdm.PdmLite is not null || LoadBackup(store) is not { } backup)
            {
                return Results.Problem(title: "Nothing to put back", detail: "Set up has not been run, or was already reverted.", statusCode: StatusCodes.Status409Conflict);
            }

            string? Was(string key, string? current) => backup.SaveFolders.TryGetValue(key, out var value) ? value : current;
            store.Change(s => s with
            {
                OutputFolder = Was("parts", s.OutputFolder), BatchFolder = Was("batch", s.BatchFolder),
                ProfileFolder = Was("profiles", s.ProfileFolder), BearingFolder = Was("bearings", s.BearingFolder),
            });
            if (backup.SaveFolders.Count > 0)
            {
                notes.Add("The save folders are as they were before.");
                backup.SaveFolders.Clear();
            }

            // From before it was kept, what was added follows from the library's folder
            var ours = backup.Added ?? new Dictionary<string, string[]>
            {
                [FileLocations.DesignLibrary] = [LibraryPaths.At(backup.Root).DesignLibraryEntry],
                [FileLocations.WeldmentProfiles] = [LibraryPaths.At(backup.Root).WeldmentProfiles],
            };
            if (backup.Locations.Count == 0)
            {
                notes.Add("Set up had not changed SOLIDWORKS' lists, so nothing in them is put back.");
            }

            var before = new VaultLocationsBackup(backup.Locations.ToDictionary(), ours);
            foreach (var key in before.Before.Keys)
            {
                try
                {
                    await cad.Invoke(a =>
                    {
                        a.SetFileLocation(key, FileLocations.PutBack(key, a.GetFileLocation(key), before));
                        return 0;
                    });
                    backup.Locations.Remove(key);
                    notes.Add($"{key}: put back.");
                }
                catch (CadException ex)
                {
                    notes.Add($"{key} not put back: {ex.Message} Start SOLIDWORKS and press Put back again.");
                }
            }

            if (backup.Locations.Count == 0)
            {
                Forget(BackupPath(store), notes);
            }
            else
            {
                SaveBackup(store, backup);
            }

            notes.Add("The library folder and its files are left where they are.");
            return Results.Ok(await StateAsync(cad, store, pdm, notes));
        }));
    }

    /// <summary>Where the library goes, and why not if it can't.</summary>
    internal static async Task<(LibraryPaths? Paths, bool InVault, string? Problem)> WhereAsync(CadWorker cad, UserSettingsStore store, PdmService pdm)
    {
        if (!pdm.Enabled)
        {
            if (store.Load().LibraryInProgram)
            {
                return (LibraryPaths.InProgram(AppContext.BaseDirectory), false, null);
            }

            try
            {
                // While SOLIDWORKS still has the vault's folder in that list, what it was before says where its own is
                var own = FileLocations.Default(LoadVaultBackup(store)?.Before.GetValueOrDefault(FileLocations.DesignLibrary)
                    ?? await cad.Invoke(a => a.GetFileLocation(FileLocations.DesignLibrary)));
                return own is null
                    ? (null, false, "SOLIDWORKS has no design library folder listed.")
                    : (LibraryPaths.NextTo(own), false, null);
            }
            catch (BackupException ex)
            {
                return (null, false, ex.Message);
            }
            catch (CadException ex)
            {
                return (null, false, $"The library goes beside SOLIDWORKS' design library, which needs SOLIDWORKS running to find it (or choose \"Next to the program\"): {ex.Message}");
            }
        }

        if (pdm.Session(out var problem) is not { } session)
        {
            return (null, true, problem);
        }

        var folder = store.Load().Pdm?.LibraryFolder;
        var paths = pdm.PdmLite is null ? LibraryPaths.InVault(session.Config.VaultRoot, folder) : LibraryPaths.InPdmLite(session.Config.VaultRoot, folder);
        return session.IsInsideVault(Path.Combine(paths.Root, "x"))
            ? (paths, true, null)
            : (null, true, $"The library folder ({paths.Root}) is not inside the vault's folder ({session.Config.VaultRoot}).");
    }

    /// <summary>Where SOLIDWORKS' installer puts its own folders.</summary>
    private static readonly string[] CadFolders =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SolidWorks"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "SOLIDWORKS Corp"),
    ];

    /// <summary>Puts the vault's folders in SOLIDWORKS' lists, and takes the others out that aren't to stay.</summary>
    private static async Task<List<string>> UseVaultAsync(CadWorker cad, UserSettingsStore store, LibraryPaths paths, Dictionary<string, string[]>? keep)
    {
        var notes = new List<string>();
        try
        {
            var current = await ReadLocations(cad);
            var known = LoadVaultBackup(store);
            var changes = FileLocations.PlanVault(paths, current, known, keep, CadFolders);
            // Only the first time remembers what was there
            var backup = known ?? new VaultLocationsBackup(current.ToDictionary(c => c.Key, c => c.Value.ToArray()), new Dictionary<string, string[]>());
            var added = changes.ToDictionary(c => c.Key, c => (string[])[.. (backup.Added.GetValueOrDefault(c.Key) ?? []).Append(c.After[0]).Distinct(StringComparer.OrdinalIgnoreCase)]);
            if (known is null || added.Any(a => a.Value.Length != (backup.Added.GetValueOrDefault(a.Key)?.Length ?? 0)))
            {
                SafeFile.Write(VaultBackupPath(store), JsonSerializer.Serialize(backup with { Added = added }, Json));
            }

            foreach (var change in changes)
            {
                try
                {
                    if (change.Changes)
                    {
                        await cad.Invoke(a =>
                        {
                            a.SetFileLocation(change.Key, change.After);
                            return 0;
                        });
                    }

                    var gone = change.Outside.Where(o => !o.Keep).Select(o => o.Path).ToList();
                    var stays = change.Outside.Where(o => o.Keep).Select(o => o.Path).ToList();
                    notes.Add($"{change.Label}: SOLIDWORKS uses {change.After[0]}." +
                        (gone.Count > 0 ? $" Taken out of its list: {string.Join(", ", gone)}." : "") +
                        (stays.Count > 0 ? $" Still in it, outside the vault: {string.Join(", ", stays)}." : ""));
                }
                catch (CadException ex)
                {
                    notes.Add($"{change.Label} not changed: {ex.Message}");
                }
            }

            await cad.RefreshLibraries();
        }
        catch (CadException ex)
        {
            notes.Add($"The folders are made, but SOLIDWORKS does not use them yet: {ex.Message} Start SOLIDWORKS and press Set up again.");
        }

        return notes;
    }

    /// <summary>Gives SOLIDWORKS its lists from before the vault's folders. Nothing to do and nothing to say when they weren't put in.</summary>
    internal static async Task<List<string>> PutBackVaultAsync(CadWorker cad, UserSettingsStore store)
    {
        var notes = new List<string>();
        VaultLocationsBackup? backup;
        try
        {
            backup = LoadVaultBackup(store);
        }
        catch (BackupException ex)
        {
            return [$"SOLIDWORKS' lists of folders are not put back. {ex.Message}"];
        }

        if (backup is null)
        {
            return notes;
        }

        var failed = false;
        foreach (var key in backup.Before.Keys)
        {
            var label = key == FileLocations.DesignLibrary ? "Design Library" : "Weldment profiles";
            try
            {
                await cad.Invoke(a =>
                {
                    a.SetFileLocation(key, FileLocations.PutBack(key, a.GetFileLocation(key), backup));
                    return 0;
                });
                notes.Add($"{label}: SOLIDWORKS' list is as it was before.");
            }
            catch (CadException ex)
            {
                failed = true;
                notes.Add($"{label}: SOLIDWORKS still uses the vault's folder. {ex.Message} Start SOLIDWORKS, then press Put back under Manage > Library Set-up.");
            }
        }

        if (!failed)
        {
            Forget(VaultBackupPath(store), notes);
            await cad.RefreshLibraries();
        }

        return notes;
    }

    private static async Task<Dictionary<string, IReadOnlyList<string>>> ReadLocations(CadWorker cad)
    {
        var current = new Dictionary<string, IReadOnlyList<string>>();
        foreach (var key in (string[])[FileLocations.DesignLibrary, FileLocations.WeldmentProfiles])
        {
            current[key] = await cad.Invoke(a => a.GetFileLocation(key));
        }

        return current;
    }

    private static async Task<object> StateAsync(CadWorker cad, UserSettingsStore store, PdmService pdm, List<string> notes)
    {
        var (paths, inVault, problem) = await WhereAsync(cad, store, pdm);
        VaultLocationsBackup? vaultBackup = null;
        var applied = false;
        try
        {
            vaultBackup = LoadVaultBackup(store);
            applied = vaultBackup is not null || (pdm.PdmLite is null && LoadBackup(store) is not null);
        }
        catch (BackupException ex)
        {
            // Said instead of a plan, which would be a guess without it
            (paths, problem) = (null, ex.Message);
        }

        object? locations = null;
        string? locationsNote = null;
        if (paths is not null)
        {
            try
            {
                var current = await ReadLocations(cad);
                var plan = pdm.PdmLite is null
                    ? FileLocations.Plan(paths, current)
                    : FileLocations.PlanVault(paths, current, vaultBackup, null, CadFolders);
                locations = plan.Select(c => new { c.Key, c.Label, c.Current, c.After, c.Changes, c.Outside }).ToList();
            }
            catch (CadException ex)
            {
                locationsNote = ex.Message;
            }
        }

        var settings = store.Load();
        return new
        {
            root = paths?.Root,
            inVault,
            inProgram = store.Load().LibraryInProgram,
            problem,
            applied,
            byTab = paths?.ByTab == true,
            vaultLeft = pdm.PdmLite is null && vaultBackup is not null,
            folders = paths?.All.Select(f => new { path = f, exists = Directory.Exists(f) }),
            saveFolders = paths is null ? null : paths.ByTab ? [.. LibraryTab.All.Select(t => new { label = t.Label, current = (string?)paths.For(t), after = paths.For(t) })] : new[]
            {
                new { label = "Parts", current = settings.OutputFolder, after = paths.Parts },
                new { label = "Batch libraries", current = settings.BatchFolder, after = paths.Parts },
                new { label = "Weldment profiles", current = settings.ProfileFolder, after = paths.WeldmentProfiles },
                new { label = "Bearings", current = settings.BearingFolder, after = paths.Bearings },
            },
            locations,
            locationsNote,
            notes,
        };
    }

    private static string VaultBackupPath(UserSettingsStore store) => Path.Combine(store.Folder, "library-backup-vault.json");

    private static VaultLocationsBackup? LoadVaultBackup(UserSettingsStore store) =>
        Read<VaultLocationsBackup>(VaultBackupPath(store), b => b is { Before: not null, Added: not null });

    private static string BackupPath(UserSettingsStore store) => Path.Combine(store.Folder, "library-backup.json");

    private static LibraryBackup? LoadBackup(UserSettingsStore store) =>
        Read<LibraryBackup>(BackupPath(store), b => b is { Root: not null, Locations: not null, SaveFolders: not null });

    private static void SaveBackup(UserSettingsStore store, LibraryBackup backup) =>
        SafeFile.Write(BackupPath(store), JsonSerializer.Serialize(backup, Json));

    /// <returns>Null when there is no such file.</returns>
    /// <exception cref="BackupException">There is one, but what it says is lost or can't be read now.</exception>
    private static T? Read<T>(string path, Func<T, bool> whole) where T : class
    {
        if (!File.Exists(path))
        {
            return null;
        }

        const string Instead = "It says what SOLIDWORKS' lists of folders were before Set up, so it is left as it is and nothing is changed. " +
            "Mend it, or set the lists right in SOLIDWORKS (System Options, File Locations), move the file away and look here again.";
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path)) is { } read && whole(read)
                ? read
                : throw new BackupException($"The backup {path} is damaged. {Instead}");
        }
        catch (JsonException ex)
        {
            throw new BackupException($"The backup {path} is damaged. {Instead}", ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new BackupException($"The backup {path} can't be read now ({ex.Message.TrimEnd('.')}). Nothing is changed. Try again.", ex);
        }
    }

    /// <summary>Everything is put back, so the backup has done its work.</summary>
    private static void Forget(string path, List<string> notes)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            notes.Add($"The backup {path} could not be removed: {ex.Message} Press Put back again.");
        }
    }
}

internal sealed record LibraryLocationRequest(bool InProgram);

/// <param name="Keep">With PDMLite: the folders outside the vault that stay in each list. Null = the usual choice.</param>
/// <param name="ExpectedInVault">What the page showed as the state's inVault. When it is no longer so, nothing is changed (409).</param>
internal sealed record LibraryApplyRequest(Dictionary<string, string[]>? Keep = null, bool? ExpectedInVault = null);

/// <summary>What Set up replaced, kept so Revert can put it back: the CAD lists as they were, and the save folders.</summary>
internal sealed record LibraryBackup(string Root, Dictionary<string, string[]> Locations, Dictionary<string, string?> SaveFolders)
{
    /// <summary>What Set up put into each list. Null in a backup from before this was kept.</summary>
    public Dictionary<string, string[]>? Added { get; init; }
}

/// <summary>There is a backup of the owner's lists, but it can't be read.</summary>
internal sealed class BackupException(string message, Exception? inner = null) : Exception(message, inner);
