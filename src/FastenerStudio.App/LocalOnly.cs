using Microsoft.AspNetCore.HostFiltering;

namespace FastenerStudio.App;

/// <summary>What keeps other web sites, open in the same browser, away from the program.</summary>
internal static class LocalOnly
{
    /// <summary>The name the page is shown under. Browsers send any *.localhost name to this computer (RFC 6761), so
    /// it needs no hosts-file entry or administrator, and the address bar reads fastlib.localhost:5137.</summary>
    public const string Name = "fastlib.localhost";

    /// <summary>Answers only to the names of this computer: stops a web site reaching the API through a DNS name of its own.</summary>
    public static void AddLocalOnly(this IServiceCollection services) =>
        services.Configure<HostFilteringOptions>(o => o.AllowedHosts = ["localhost", "127.0.0.1", Name]);

    /// <summary>Changes only from this program's own page: another site may send a form here, but the browser marks it with
    /// that site's origin. Nor may one show this page inside its own, to have its buttons clicked unseen.</summary>
    public static void UseLocalOnly(this WebApplication app) => app.Use(async (context, next) =>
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

        context.Response.Headers.XFrameOptions = "DENY";
        context.Response.Headers.ContentSecurityPolicy = "frame-ancestors 'none'";
        await next(context);
    });
}
