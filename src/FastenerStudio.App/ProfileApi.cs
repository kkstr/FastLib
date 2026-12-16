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

        api.MapPost("/profiles/batch/plan", (ProfileBatchPlanRequest request) =>
        {
            var items = ProfileBatchPlanner.Plan(request.Batch);
            var folder = ApiSupport.CleanFolder(request.Folder);
            return Results.Ok(new
            {
                total = items.Count,
                valid = items.Count(i => i.IsValid),
                invalid = items.Where(i => !i.IsValid).Select(i => new { i.Label, message = string.Join(" ", i.Problems) }),
                folder = folder is not null && Directory.Exists(folder) ? BatchPlanner.Inspect(items, folder) : null,
            });
        });

        api.MapPost("/profiles/batch/start", async (ProfileBatchStartRequest request, CadWorker cad, BatchService batch,
            UserSettingsStore store) =>
        {
            if (!cad.SupportsProfiles)
            {
                return NotSupported(cad);
            }

            var folder = ApiSupport.CleanFolder(request.Folder);
            var (started, problem) = await ApiSupport.StartBatch(cad, batch, ProfileBatchPlanner.Plan(request.Batch), folder,
                request.ReplaceExisting);
            if (started)
            {
                store.Save(store.Load() with { ProfileFolder = folder });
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
            Built[result.DocumentTitle] = new BuiltProfile(subFolder, fileName, expected);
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

    private static async Task<IResult> SaveAsync(ProfileSaveRequest request, CadWorker cad, UserSettingsStore store)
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
        if (root is null || !Directory.Exists(root))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["folder"] = ["Enter the full path of your existing weldment profiles folder."],
            });
        }

        try
        {
            var folder = Path.Combine(root, profile.SubFolder);
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, profile.FileName);
            var result = await cad.Invoke(a => a.Save(request.DocumentTitle!, path, request.Overwrite));
            CheckResult? test = null;
            if (result.Status == CadSaveStatus.Saved)
            {
                store.Save(store.Load() with { ProfileFolder = root });
                if (result.DocumentTitle is { } title)
                {
                    Built[title] = profile;
                }

                if (request.Test)
                {
                    test = await cad.Invoke(a => a.TestWeldmentProfile(path).Check(profile.Sketch));
                }
            }

            return Results.Ok(new { result.Status, result.Message, result.Path, result.DocumentTitle, test });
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

    private sealed record BuiltProfile(string SubFolder, string FileName, ExpectedSketch Sketch);
}

internal sealed record ProfileSaveRequest(string? DocumentTitle, string? Folder, bool Overwrite = false, bool Test = false);

internal sealed record ProfileBatchPlanRequest(ProfileBatchRequest Batch, string? Folder = null);

internal sealed record ProfileBatchStartRequest(ProfileBatchRequest Batch, string? Folder, bool ReplaceExisting = false);
