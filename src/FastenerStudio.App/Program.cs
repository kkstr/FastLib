using System.Diagnostics;
using System.Net;

var builder = WebApplication.CreateBuilder(args);

// Local only: never listen on a network interface. Port 0 = pick a free port.
// In Development a fixed port is used so the Vite dev server can proxy /api.
var port = builder.Environment.IsDevelopment() ? 5136 : 0;
builder.WebHost.ConfigureKestrel(o => o.Listen(IPAddress.Loopback, port));

var app = builder.Build();

app.MapGet("/api/health", () => Results.Ok(new
{
    app = "FastenerStudio",
    version = typeof(Program).Assembly.GetName().Version?.ToString(),
}));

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
