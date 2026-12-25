using System.Collections.Concurrent;
using FastenerStudio.Core.Batch;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Drawing;
using FastenerStudio.Core.Profiles;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.App;

/// <summary>Weldment profiles: every value the UI shows comes from the core.</summary>
internal static class ProfileApi
{
    /// <summary>The profiles built since the program started, so a save puts the right content in the right
    /// place whatever the page shows by then. The page never supplies a file name or sub-folder.</summary>
    private static readonly ConcurrentDictionary<string, BuiltProfile> Built = new();

    public static void MapProfiles(this RouteGroupBuilder api)
    {
        api.MapGet("/profiles/types", () => ProfileCatalogue.Types.Select(t => new
        {
            t.Key,
            t.Region,
            t.Label,
            t.Standard,
            t.Unit,
            Sizes = t.Sizes.Select(s => s.Label),
        }));

        api.MapGet("/profiles/csv", () => Results.Ok(ProfileExtras.State()));

        api.MapPost("/profiles/csv", (CsvRequest request, UserSettingsStore store) =>
            request.Text is { Length: > 0 and <= ProfileExtras.MaxBytes } text
                ? ProfileExtras.Import(store, text)
                : Results.BadRequest(new { error = "That is not a CSV file of profile sizes (empty, or over 5 MB)." }));

        api.MapPost("/profiles/csv/clear", (UserSettingsStore store) => Results.Ok(ProfileExtras.Clear(store)));

        api.MapGet("/profiles/csv/export", () => Results.Text(ProfileCsv.Export(ProfileCatalogue.Types), "text/csv"));

        api.MapPost("/profiles/drawing", (ProfileRequest request) =>
        {
            var evaluation = ProfileEvaluator.Evaluate(request);
            return evaluation.IsValid
                ? Results.Ok(ProfileDrawingSheet.Build(evaluation))
                : Results.ValidationProblem(new Dictionary<string, string[]> { ["profile"] = [.. evaluation.Problems] });
        });

        api.MapPost("/profiles/check", (ProfileRequest request) =>
        {
            var evaluation = ProfileEvaluator.Evaluate(request);
            return new { evaluation, sheet = evaluation.IsValid ? ProfileDrawingSheet.Build(evaluation) : null };
        });

        api.MapPost("/profiles/evaluate", (ProfileRequest request) => Results.Ok(ProfileEvaluator.Evaluate(request)));

        api.MapPost("/profiles/build", BuildAsync);
        api.MapPost("/profiles/save", SaveAsync);

        api.MapPost("/profiles/batch/plan", (ProfileBatchPlanRequest request, PdmService pdm) =>
            ApiSupport.Plan(ProfileBatchPlanner.Plan(request.Batch), ApiSupport.CleanFolder(request.Folder), pdm));

        api.MapPost("/profiles/batch/start", async (ProfileBatchStartRequest request, CadWorker cad, BatchService batch,
            PdmService pdm) =>
        {
            if (!cad.SupportsProfiles)
            {
                return NotSupported(cad);
            }

            var folder = ApiSupport.CleanFolder(request.Folder);
            var (started, problem) = await ApiSupport.StartBatch(cad, batch, pdm, ProfileBatchPlanner.Plan(request.Batch), folder,
                request.ReplaceExisting);
            if (started)
            {
                pdm.Remember(s => s with { ProfileFolder = folder });
            }

            return problem ?? Results.Ok(new { progress = batch.Progress });
        });
    }

    private static IResult NotSupported(CadWorker cad) => Results.Problem(
        title: $"Weldment profiles can't be made in {cad.AdapterName}", statusCode: StatusCodes.Status409Conflict);

    private static async Task<IResult> BuildAsync(ProfileRequest request, CadWorker cad)
    {
        if (!cad.SupportsProfiles)
        {
            return NotSupported(cad);
        }

        var evaluation = ProfileEvaluator.Evaluate(request);
        if (!evaluation.IsValid)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["profile"] = [.. evaluation.Problems] });
        }

        var recipe = ProfileRecipe.Build(evaluation);
        var expected = recipe.ExpectedSketch!;
        try
        {
            var result = await cad.Invoke(a => a.Build(recipe));
            var fileName = evaluation.FileStem + ProfileBatchPlanner.Extension;
            var subFolder = Path.Combine(evaluation.RegionFolder, evaluation.TypeFolder);
            Built[result.DocumentTitle] = new BuiltProfile(subFolder, fileName, evaluation.EarlierFileStem + ProfileBatchPlanner.Extension, expected);
            return Results.Ok(new
            {
                document = result.DocumentTitle,
                fileName,
                subFolder,
                checks = result.Sketch is null ? [] : GeometryCheck.Compare(expected, result.Sketch),
                warnings = result.Warnings,
                featureTree = result.FeatureTree,
            });
        }
        catch (CadException ex)
        {
            return ApiSupport.CadProblem(ex);
        }
    }

    private static async Task<IResult> SaveAsync(ProfileSaveRequest request, CadWorker cad, PdmService pdm)
    {
        if (!cad.SupportsProfiles)
        {
            return NotSupported(cad);
        }

        if (!Built.TryGetValue(request.DocumentTitle ?? "", out var profile))
        {
            return Results.Ok(new { status = CadSaveStatus.NotFound, message = "Build the profile again, then save it." });
        }

        var root = ApiSupport.CleanFolder(request.Folder);
        if (root is null || (!Directory.Exists(root) && !pdm.Enabled))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["folder"] = ["Enter the full path of your existing weldment profiles folder."],
            });
        }

        try
        {
            var folder = Path.Combine(root, profile.SubFolder);
            var checkIn = request.CheckIn != false;
            if (!checkIn || !pdm.Enabled)
            {
                Directory.CreateDirectory(folder);
            }

            var path = Path.Combine(folder, profile.FileName);
            CheckResult? test = null;
            async Task<string?> Problem(string saved)
            {
                test = await cad.Invoke(a => a.TestWeldmentProfile(saved).Check(profile.Sketch));
                return test.Pass ? null : $"failed the structural member test (expected {test.Expected}, got {test.Actual})";
            }

            var result = await VaultSave.Run(cad, pdm, checkIn, request.DocumentTitle!, path, request.Overwrite, null, request.Test ? Problem : null);
            if (result.Status == CadSaveStatus.Saved)
            {
                pdm.Remember(s => s with { ProfileFolder = root });
                if (result.DocumentTitle is { } title)
                {
                    Built[title] = profile;
                }

                if (request.Test && test is null) // for a vault it was done before the check-in
                {
                    await Problem(result.Path ?? path);
                }

                if (profile.EarlierFileName != profile.FileName && File.Exists(Path.Combine(folder, profile.EarlierFileName)))
                {
                    result = result with { Message = $"{result.Message} The same profile is there under its earlier name too, {profile.EarlierFileName}: that file is left as it is." };
                }
            }

            return Results.Ok(new { result.Status, result.Message, result.Path, result.DocumentTitle, result.CheckInFailed, test });
        }
        catch (CadException ex)
        {
            return ApiSupport.CadProblem(ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Results.Ok(new { status = CadSaveStatus.Failed, message = ex.Message });
        }
    }

    private sealed record BuiltProfile(string SubFolder, string FileName, string EarlierFileName, ExpectedSketch Sketch);
}

internal sealed record ProfileSaveRequest(string? DocumentTitle, string? Folder, bool Overwrite = false, bool Test = false,
    bool? CheckIn = null);

internal sealed record ProfileBatchPlanRequest(ProfileBatchRequest Batch, string? Folder = null);

internal sealed record ProfileBatchStartRequest(ProfileBatchRequest Batch, string? Folder, bool ReplaceExisting = false);

internal sealed record CsvRequest(string? Text);

/// <summary>
/// The owner's own profile sizes (the macro's "Extra sizes CSV"). The page sends the file's text; it is kept as
/// <c>profiles-extra.csv</c> next to the settings and put over the built-in catalogue each time the program starts.
/// The page never supplies a path.
/// </summary>
internal static class ProfileExtras
{
    public const int MaxBytes = 5_000_000;

    private const string FileName = "profiles-extra.csv";
    private static readonly Lock Gate = new();
    private static ProfileCsvReport _report = ProfileCsvReport.None;
    private static bool _active;

    public static void Load(UserSettingsStore store)
    {
        var path = Path.Combine(store.Folder, FileName);
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length <= MaxBytes)
            {
                lock (Gate)
                {
                    _report = ProfileCatalogue.UseExtra(File.ReadAllText(path));
                    _active = true;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Unreadable: the built-in catalogue stays
        }
    }

    public static object State()
    {
        lock (Gate)
        {
            return new { active = _active, report = _active ? _report.Summary : null, types = ProfileCatalogue.Types.Count };
        }
    }

    /// <summary>A file with nothing usable in it is refused, so that a wrong choice doesn't take away the sizes that are there.</summary>
    public static IResult Import(UserSettingsStore store, string text)
    {
        var found = ProfileCsv.Apply(text, ProfileCatalogue.BuiltIn).Report;
        if (found.Added + found.Changed + found.NewTypes == 0)
        {
            var why = found.FirstProblem is { } first ? $" ({first})" : "";
            return Results.BadRequest(new { error = $"That file has no profile sizes that can be used{why}. Nothing was changed." });
        }

        lock (Gate)
        {
            _report = ProfileCatalogue.UseExtra(text);
            _active = true;
            try
            {
                SafeFile.Write(Path.Combine(store.Folder, FileName), text);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Used for this run, but not kept
            }

            return Results.Ok(new { active = true, report = _report.Summary, types = ProfileCatalogue.Types.Count });
        }
    }

    public static object Clear(UserSettingsStore store)
    {
        lock (Gate)
        {
            ProfileCatalogue.UseExtra(null);
            _report = ProfileCsvReport.None;
            _active = false;
            try
            {
                File.Delete(Path.Combine(store.Folder, FileName));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Gone for this run
            }

            return new { active = false, report = (string?)null, types = ProfileCatalogue.Types.Count };
        }
    }
}
