using System.Diagnostics;
using System.Net;
using System.Reflection;
using FastenerStudio.App;
using FastenerStudio.Cad.SolidWorks;
using System.Text.Json.Serialization;
using FastenerStudio.Core.Batch;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Preview;
using FastenerStudio.Core.Recipes;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);

// Local only: never listen on a network interface. Port 0 = pick a free port.
// In Development a fixed port is used so the Vite dev server can proxy /api.
var port = builder.Environment.IsDevelopment() ? 5136 : 0;
builder.WebHost.ConfigureKestrel(o => o.Listen(IPAddress.Loopback, port));

builder.Services.AddSingleton<ICadAdapter, SolidWorksAdapter>();
builder.Services.AddSingleton<CadWorker>();
builder.Services.AddSingleton<BatchService>();
builder.Services.AddSingleton<UserSettingsStore>();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

// The built web UI is embedded in the exe (web/dist -> wwwroot).
var webFiles = new ManifestEmbeddedFileProvider(Assembly.GetExecutingAssembly(), "wwwroot");
app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = webFiles });
app.UseStaticFiles(new StaticFileOptions { FileProvider = webFiles });

var api = app.MapGroup("/api");

api.MapGet("/health", () => Results.Ok(new
{
    app = "FastenerStudio",
    version = typeof(Program).Assembly.GetName().Version?.ToString(),
}));

api.MapGet("/cad/status", (CadWorker cad) => CadCall(cad, a => a.GetStatus()));

api.MapPost("/cad/connect", (CadWorker cad) => CadCall(cad, a => a.Connect()));

api.MapPost("/cad/test-cylinder", async (CylinderRequest request, CadWorker cad) =>
{
    var errors = TestParts.ValidateCylinder(request.DiameterMm, request.LengthMm);
    if (errors.Count > 0)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["cylinder"] = [.. errors] });
    }

    var recipe = TestParts.Cylinder(request.DiameterMm, request.LengthMm);
    try
    {
        var result = await cad.Invoke(a => a.Build(recipe));
        var checks = recipe.Expected is not null && result.Measured is not null
            ? GeometryCheck.Compare(recipe.Expected, result.Measured)
            : [];
        return Results.Ok(new { document = result.DocumentTitle, checks, warnings = result.Warnings });
    }
    catch (CadException ex)
    {
        return CadProblem(ex);
    }
});

api.MapGet("/settings", (UserSettingsStore store) => store.Load());

// Never saves on its own: only this explicit call saves, and it asks before overwriting.
api.MapPost("/cad/save", async (SaveRequest request, CadWorker cad, UserSettingsStore store) =>
{
    var fileName = request.FileName?.Trim() ?? "";
    if (fileName.Length == 0 || Path.GetFileName(fileName) != fileName || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
        || !fileName.EndsWith(".SLDPRT", StringComparison.OrdinalIgnoreCase))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["fileName"] = ["Not a valid part file name."] });
    }

    var folder = CleanFolder(request.Folder);
    if (folder is null)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["folder"] = ["Enter the full path of an existing folder, e.g. C:\\Fasteners"] });
    }

    var result = await cad.Invoke(a => a.Save(request.DocumentTitle, Path.Combine(folder, fileName), request.Overwrite));
    if (result.Status == CadSaveStatus.Saved)
    {
        store.Save(store.Load() with { OutputFolder = folder });
    }

    return Results.Ok(result);
});

api.MapGet("/cad/documents/{title}/mesh", (string title, CadWorker cad) => CadCall(cad, a => a.GetMesh(title)));

// ---- Fasteners: every value the UI shows comes from the core.

api.MapGet("/fasteners/types", () => FastenerTypes.All.Select(t => new
{
    t.Id,
    t.Label,
    t.Name,
    t.CoarseStandard,
    t.FineStandard,
    t.Grades,
    t.DefaultGrade,
    t.PartiallyThreaded,
    t.NeedsLength,
    t.HasThread,
    t.OptionFlags,
    Sizes = FastenerTypes.SizesFor(t).Select(s => s.Label),
}));

api.MapGet("/fasteners/{typeId}/{size}/options", (string typeId, string size) =>
    FastenerCatalog.Options(typeId, size) is { } options ? Results.Ok(options) : Results.NotFound());

api.MapPost("/fasteners/evaluate", (FastenerRequest request) => Results.Ok(Summary(FastenerCatalog.Evaluate(request))));

// Instant preview from the recipe: no CAD system needed.
api.MapPost("/fasteners/preview", (FastenerRequest request) =>
{
    var evaluation = FastenerCatalog.Evaluate(request);
    return evaluation.IsValid
        ? Results.Ok(RecipeMesher.FromRecipe(FastenerCatalog.BuildRecipe(evaluation)))
        : Results.ValidationProblem(new Dictionary<string, string[]> { ["fastener"] = [.. evaluation.Problems] });
});

api.MapPost("/fasteners/build", async (FastenerRequest request, CadWorker cad) =>
{
    var evaluation = FastenerCatalog.Evaluate(request);
    if (!evaluation.IsValid)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["fastener"] = [.. evaluation.Problems] });
    }

    var recipe = FastenerCatalog.BuildRecipe(evaluation);
    try
    {
        var result = await cad.Invoke(a => a.Build(recipe));
        var checks = recipe.Expected is not null && result.Measured is not null
            ? GeometryCheck.Compare(recipe.Expected, result.Measured)
            : [];
        return Results.Ok(new
        {
            document = result.DocumentTitle,
            fileName = evaluation.FileStem + ".SLDPRT",
            checks,
            warnings = result.Warnings,
            measuredVolumeMm3 = result.Measured?.VolumeMm3,
            featureTree = result.FeatureTree,
        });
    }
    catch (CadException ex)
    {
        return CadProblem(ex);
    }
});

// ---- Batch: a library of one type. The only call that saves many files, always started by the user.

api.MapPost("/batch/plan", (BatchPlanRequest request) =>
{
    var items = BatchPlanner.Plan(request.Batch);
    var folder = CleanFolder(request.Folder);
    var state = folder is not null && Directory.Exists(folder) ? BatchPlanner.Inspect(items, folder) : null;
    return Results.Ok(new
    {
        total = items.Count,
        valid = items.Count(i => i.Evaluation.IsValid),
        invalid = items.Where(i => !i.Evaluation.IsValid)
            .Select(i => new { i.Label, message = string.Join(" ", i.Evaluation.Problems) }),
        folder = state,
    });
});

api.MapPost("/batch/start", async (BatchStartRequest request, CadWorker cad, BatchService batch, UserSettingsStore store) =>
{
    var folder = CleanFolder(request.Folder);
    if (folder is null || !Directory.Exists(folder))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["folder"] = ["Enter the full path of an existing folder, e.g. C:\\Fasteners"] });
    }

    var items = BatchPlanner.Plan(request.Batch);
    if (items.Count == 0)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["batch"] = ["There is nothing to build."] });
    }

    var status = await cad.Invoke(a => a.GetStatus());
    if (!status.IsConnected)
    {
        return Results.Problem(title: "Not connected", detail: status.Message, statusCode: StatusCodes.Status409Conflict);
    }

    if (!batch.TryStart(new BatchJob(items, folder, request.ReplaceExisting)))
    {
        return Results.Problem(title: "A batch is already running", statusCode: StatusCodes.Status409Conflict);
    }

    store.Save(store.Load() with { BatchFolder = folder });
    return Results.Ok(new { progress = batch.Progress });
});

api.MapGet("/batch", (BatchService batch) => new { progress = batch.Progress });

api.MapPost("/batch/cancel", (BatchService batch) =>
{
    batch.Cancel();
    return new { progress = batch.Progress };
});

api.MapFallback(() => Results.NotFound());
app.MapFallbackToFile("index.html", new StaticFileOptions { FileProvider = webFiles });

app.Lifetime.ApplicationStarted.Register(() =>
{
    var url = app.Urls.FirstOrDefault();
    app.Logger.LogInformation("FastenerStudio listening on {Url}", url);
    if (url is not null && !app.Environment.IsDevelopment() && !args.Contains("--no-browser"))
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
});

app.Run();

static async Task<IResult> CadCall<T>(CadWorker cad, Func<ICadAdapter, T> call)
{
    try
    {
        return Results.Ok(await cad.Invoke(call));
    }
    catch (CadException ex)
    {
        return CadProblem(ex);
    }
}

static IResult CadProblem(CadException ex) => Results.Problem(
    title: string.IsNullOrEmpty(ex.Step) ? "CAD operation failed" : $"CAD operation failed at: {ex.Step}",
    detail: ex.Message,
    statusCode: StatusCodes.Status502BadGateway);

// A full folder path as typed or pasted (quotes and all), or null.
static string? CleanFolder(string? text)
{
    var folder = text?.Trim().Trim('"') ?? "";
    return folder.Length > 0 && Path.IsPathFullyQualified(folder) ? folder : null;
}

static object Summary(FastenerEvaluation e) => new
{
    valid = e.IsValid,
    e.Problems,
    e.Suggestion,
    e.Standard,
    fileName = e.IsValid || e.FileStem.Length > 0 ? e.FileStem + ".SLDPRT" : "",
    e.Description,
    e.IsCustom,
    e.Dimensions,
    e.Properties,
    grade = e.Spec?.Grade,
    material = e.Spec?.Material,
    length = (e.Spec as ILengthSpec)?.Length,
    pitch = e.Spec?.Pitch,
};

internal sealed record CylinderRequest(double DiameterMm, double LengthMm);

internal sealed record SaveRequest(string DocumentTitle, string? Folder, string? FileName, bool Overwrite = false);

internal sealed record BatchPlanRequest(BatchRequest Batch, string? Folder = null);

internal sealed record BatchStartRequest(BatchRequest Batch, string? Folder, bool ReplaceExisting = false);
