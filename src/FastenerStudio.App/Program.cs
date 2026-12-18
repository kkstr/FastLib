using System.Net;
using System.Reflection;
using FastenerStudio.App;
using FastenerStudio.Cad.Inventor;
using FastenerStudio.Cad.SolidWorks;
using System.Text.Json.Serialization;
using FastenerStudio.Core.Batch;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Drawing;
using FastenerStudio.Core.Recipes;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.Extensions.FileProviders;

// Not a run of the program: save this computer's CAD artwork for builds to carry (installer\save-art.ps1)
if (args is ["--save-art", var artFolder])
{
    BakedArt.Save(artFolder);
    return;
}

// Nor is this: read NSK's catalogue into the CSV builds carry (installer\read-nsk.ps1)
if (args is ["--read-nsk", var pdf, var csv])
{
    NskPdf.Read(pdf, csv);
    return;
}

var builder = WebApplication.CreateBuilder(args);

// Run like a user there is one program: starting it again shows its page, instead of a second one out of sight
var desktop = !builder.Environment.IsDevelopment() && !args.Contains("--no-browser");
// --background (what Windows starts at sign-in): sit in the tray and leave the page closed until asked for
var background = desktop && args.Contains("--background");
using var instance = desktop ? new SingleInstance() : null;
if (instance is { IsFirst: false })
{
    if (!background && SingleInstance.RunningAddress() is { } running)
    {
        Browser.Open(running);
    }

    return;
}

// Local only: never listen on a network interface. The same address every run, so the page can be bookmarked
// (port 0 = any free one, if something else has it). Development has its own, which the Vite dev server proxies to.
var port = builder.Environment.IsDevelopment() ? 5136 : LocalPort.Usual();
builder.WebHost.ConfigureKestrel(o => o.Listen(IPAddress.Loopback, port));
// Answer only to the names of this computer: stops a web site reaching the API through a DNS name of its own.
builder.Services.Configure<HostFilteringOptions>(o => o.AllowedHosts = ["localhost", "127.0.0.1", Browser.Name]);

builder.Services.AddSingleton<ICadAdapter, SolidWorksAdapter>();
builder.Services.AddSingleton<ICadAdapter, InventorAdapter>();
builder.Services.AddSingleton<CadRouter>();
builder.Services.AddSingleton<SolidWorksIcons>();
builder.Services.AddSingleton<InventorIcons>();
builder.Services.AddSingleton<NxIcons>();
builder.Services.AddSingleton<CadLogos>();
builder.Services.AddSingleton<CadThemes>();
builder.Services.AddSingleton<BatchService>();
builder.Services.AddSingleton<UserSettingsStore>();
builder.Services.AddSingleton<CatalogueStore>();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();
ProfileExtras.Load(app.Services.GetRequiredService<UserSettingsStore>());
if (desktop)
{
    StartWithWindows.EnsureDefault(app.Services.GetRequiredService<UserSettingsStore>());
}

// Changes only from this program's own page: another site may send a form here, but the browser marks it with
// that site's origin.
app.Use(async (context, next) =>
{
    var request = context.Request;
    if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method)
        && request.Headers.Origin.ToString() is { Length: > 0 } origin
        && !(Uri.TryCreate(origin, UriKind.Absolute, out var from)
             && string.Equals(from.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase)))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    await next(context);
});

// The built web UI is embedded in the exe (web/dist -> wwwroot).
var webFiles = new ManifestEmbeddedFileProvider(Assembly.GetExecutingAssembly(), "wwwroot");
app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = webFiles });
app.UseStaticFiles(new StaticFileOptions { FileProvider = webFiles });

var api = app.MapGroup("/api");

api.MapGet("/health", () => Results.Ok(new
{
    app = "FastLib",
    version = typeof(Program).Assembly.GetName().Version?.ToString(),
}));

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
        return ApiSupport.CadProblem(ex);
    }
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

// The CAD systems' own icons, read from their installs on this computer (never shipped with the program).
// Which icons follows the look of the page ("?look="), not the CAD system that builds. All are asked for by
// their SOLIDWORKS names.
api.MapGet("/icons/{name}", (string name, string? look, SolidWorksIcons solidWorks, InventorIcons inventor, NxIcons nx,
    HttpContext context) =>
{
    var (bytes, type) = look switch
    {
        "nx" => (BakedArt.Read($"icons/nx/{name}.png") ?? nx.Png(name), "image/png"),
        "inventor" => (BakedArt.Read($"icons/inventor/{name}.ico") ?? inventor.Icon(name), "image/x-icon"),
        _ => (BakedArt.Read($"icons/solidworks/{name}.png") ?? solidWorks.Png(name), "image/png"),
    };
    if (bytes is null)
    {
        return Results.NotFound();
    }

    context.Response.Headers.CacheControl = "max-age=3600";
    return Results.Bytes(bytes, type);
});

// The chosen CAD system's logo, for the box on the drawing sheet
api.MapGet("/cad/logo", (CadWorker cad, CadLogos logos, HttpContext context) =>
{
    if ((BakedArt.Read($"sheet/{cad.Id}.png") ?? cad.Logo() ?? logos.Png(cad.Id)) is not { } png)
    {
        return Results.NotFound();
    }

    context.Response.Headers.CacheControl = "max-age=3600";
    return Results.Bytes(png, "image/png");
});

// Application icons by system, for the title bar in their looks
api.MapGet("/cad/logo/{system}", (string system, CadLogos logos, HttpContext context) =>
{
    if ((BakedArt.Read($"logos/{system}.png") ?? logos.Png(system)) is not { } png)
    {
        return Results.NotFound();
    }

    context.Response.Headers.CacheControl = "max-age=3600";
    return Results.Bytes(png, "image/png");
});

// The colours of a look's menus, as that CAD system's own theme has them
api.MapGet("/theme/{look}", (string look, CadThemes themes) =>
    (BakedArt.Text($"themes/{look}.css") ?? themes.Css(look)) is { } css ? Results.Text(css, "text/css") : Results.NotFound());

api.MapGet("/settings", (UserSettingsStore store) => store.Load());

// How the page is dressed, remembered between runs. It says nothing about which CAD system builds.
// The PDM mode and what it needs to know about the vault. Kept only: no feature reads it yet.
api.MapPost("/settings/pdm", (PdmSettings request, UserSettingsStore store) =>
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

    store.Save(store.Load() with { Pdm = pdm });
    return Results.Ok(pdm);
});

api.MapPost("/settings/look", (LookRequest request, UserSettingsStore store) =>
{
    if (request.Look is not ("solidworks" or "inventor" or "nx"))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["look"] = ["Not a look of this page."] });
    }

    store.Save(store.Load() with { Look = request.Look });
    return Results.Ok(new { look = request.Look });
});

// Never saves on its own: only this explicit call saves, and it asks before overwriting.
api.MapPost("/cad/save", async (SaveRequest request, CadWorker cad, UserSettingsStore store) =>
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

    var result = await cad.Invoke(a => a.Save(request.DocumentTitle, Path.Combine(folder, fileName), request.Overwrite));
    if (result.Status == CadSaveStatus.Saved)
    {
        var settings = store.Load();
        store.Save(request.Bearing ? settings with { BearingFolder = folder } : settings with { OutputFolder = folder });
    }

    return Results.Ok(result);
});

// ---- Fasteners: every value the UI shows comes from the core.

api.MapGet("/fasteners/types", () => FastenerTypes.All.Select(t => new
{
    t.Id,
    t.Label,
    t.Name,
    t.ShortName,
    t.Group,
    t.CoarseStandard,
    t.FineStandard,
    t.Grades,
    t.DefaultGrade,
    t.PartiallyThreaded,
    t.NeedsLength,
    t.HasThread,
    t.HardenedId,
    t.OptionFlags,
    Sizes = FastenerTypes.SizesFor(t).Select(s => s.Label),
}));

api.MapGet("/fasteners/{typeId}/{size}/options", (string typeId, string size) =>
    FastenerCatalog.Options(typeId, size) is { } options ? Results.Ok(options) : Results.NotFound());

api.MapPost("/fasteners/evaluate", (FastenerRequest request, CadWorker cad) =>
    Results.Ok(Summary(FastenerCatalog.Evaluate(request), cad.PartExtension)));

// The verdict and, when it can be made, the drawing: what the page asks on every change.
api.MapPost("/fasteners/check", (FastenerRequest request, CadWorker cad) =>
{
    var evaluation = FastenerCatalog.Evaluate(request);
    return new { evaluation = Summary(evaluation, cad.PartExtension), sheet = evaluation.IsValid ? FastenerDrawing.Build(evaluation) : null };
});

// The 2D drawing of the choice: no CAD system needed.
api.MapPost("/fasteners/drawing", (FastenerRequest request) =>
{
    var evaluation = FastenerCatalog.Evaluate(request);
    return evaluation.IsValid
        ? Results.Ok(FastenerDrawing.Build(evaluation))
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
            fileName = evaluation.FileStem + cad.PartExtension,
            checks,
            warnings = result.Warnings,
            measuredVolumeMm3 = result.Measured?.VolumeMm3,
            featureTree = result.FeatureTree,
        });
    }
    catch (CadException ex)
    {
        return ApiSupport.CadProblem(ex);
    }
});

// ---- Batch: a library of one type. The only call that saves many files, always started by the user.

api.MapPost("/batch/plan", (BatchPlanRequest request, CadWorker cad) =>
{
    var items = ApiSupport.ForCad(BatchPlanner.Plan(request.Batch), cad);
    var folder = ApiSupport.CleanFolder(request.Folder);
    var state = folder is not null && Directory.Exists(folder) ? BatchPlanner.Inspect(items, folder) : null;
    return Results.Ok(new
    {
        total = items.Count,
        valid = items.Count(i => i.IsValid),
        invalid = items.Where(i => !i.IsValid)
            .Select(i => new { i.Label, message = string.Join(" ", i.Problems) }),
        folder = state,
    });
});

api.MapPost("/batch/start", async (BatchStartRequest request, CadWorker cad, BatchService batch, UserSettingsStore store) =>
{
    var folder = ApiSupport.CleanFolder(request.Folder);
    var (started, problem) = await ApiSupport.StartBatch(cad, batch, ApiSupport.ForCad(BatchPlanner.Plan(request.Batch), cad), folder,
        request.ReplaceExisting);
    if (started)
    {
        store.Save(store.Load() with { BatchFolder = folder });
    }

    return problem ?? Results.Ok(new { progress = batch.Progress });
});

api.MapGet("/batch", (BatchService batch) => new { progress = batch.Progress });

api.MapPost("/batch/cancel", (BatchService batch) =>
{
    batch.Cancel();
    return new { progress = batch.Progress };
});

api.MapProfiles();
api.MapBearings();
api.MapCatalogue();
api.MapMisc();
api.MapGears();
api.MapMacros();
api.MapManage();
api.MapTools();
api.MapExport();

api.MapFallback(() => Results.NotFound());
app.MapFallbackToFile("index.html", new StaticFileOptions { FileProvider = webFiles });

Thread? tray = null;
app.Lifetime.ApplicationStarted.Register(() =>
{
    var listening = app.Urls.FirstOrDefault();
    app.Logger.LogInformation("FastLib listening on {Url}", listening);
    if (listening is not null && instance is not null)
    {
        var url = Browser.Friendly(listening);
        instance.Publish(url);
        tray = TrayIcon.Start(url, app.Lifetime);
        if (!background)
        {
            Browser.Open(url);
        }
    }
});

try
{
    app.Run();
}
catch (Exception ex) when (desktop)
{
    // There is no window to have printed it in
    System.Windows.Forms.MessageBox.Show($"FastLib stopped: {ex.Message}", "FastLib",
        System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Error);
    throw;
}

// Let the icon take itself away, or it stays by the clock until the pointer passes over it
tray?.Join(TimeSpan.FromSeconds(3));

static async Task<IResult> CadCall<T>(CadWorker cad, Func<ICadAdapter, T> call)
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

static object Summary(FastenerEvaluation e, string extension) => new
{
    valid = e.IsValid,
    e.Problems,
    e.Deviations,
    e.Suggestion,
    e.Standard,
    fileName = e.IsValid || e.FileStem.Length > 0 ? e.FileStem + extension : "",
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

internal sealed record LookRequest(string? Look);

internal sealed record SaveRequest(string DocumentTitle, string? Folder, string? FileName, bool Overwrite = false,
    bool Bearing = false);

internal sealed record BatchPlanRequest(BatchRequest Batch, string? Folder = null);

internal sealed record BatchStartRequest(BatchRequest Batch, string? Folder, bool ReplaceExisting = false);
