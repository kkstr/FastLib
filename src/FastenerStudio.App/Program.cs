using System.Diagnostics;
using System.Net;
using System.Reflection;
using FastenerStudio.App;
using FastenerStudio.Cad.SolidWorks;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Recipes;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);

// Local only: never listen on a network interface. Port 0 = pick a free port.
// In Development a fixed port is used so the Vite dev server can proxy /api.
var port = builder.Environment.IsDevelopment() ? 5136 : 0;
builder.WebHost.ConfigureKestrel(o => o.Listen(IPAddress.Loopback, port));

builder.Services.AddSingleton<ICadAdapter, SolidWorksAdapter>();
builder.Services.AddSingleton<CadWorker>();
builder.Services.AddProblemDetails();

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

internal sealed record CylinderRequest(double DiameterMm, double LengthMm);
