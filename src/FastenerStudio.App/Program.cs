using System.Net;
using System.Reflection;
using System.Text.Json.Serialization;
using FastenerStudio.App;
using FastenerStudio.Cad.Inventor;
using FastenerStudio.Cad.SolidWorks;
using FastenerStudio.Core.Cad;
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
builder.Services.AddSingleton<PdmService>();
builder.Services.AddSingleton<CatalogueStore>();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();
ProfileExtras.Load(app.Services.GetRequiredService<UserSettingsStore>());
app.Services.GetRequiredService<PdmService>().BringUpToDate();
if (desktop)
{
    StartWithWindows.EnsureDefault(app.Services.GetRequiredService<UserSettingsStore>());
    app.Services.GetRequiredService<PdmService>().AdoptPdmLite();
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

api.MapCad();
api.MapArt();
api.MapSettings();
api.MapPdm();
api.MapLibrary();
api.MapFasteners();
api.MapProfiles();
api.MapBearings();
api.MapCatalogue();
api.MapMisc();
api.MapGears();
api.MapMacros();
api.MapManage();
api.MapExport();
api.MapSearch();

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
