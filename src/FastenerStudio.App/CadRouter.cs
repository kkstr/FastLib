using FastenerStudio.Core.Cad;

namespace FastenerStudio.App;

/// <summary>
/// One <see cref="CadWorker"/> per CAD system. Each request says which system it means (header "X-Cad", or
/// "?cad=" for pictures), so there is no shared "current CAD" to change under a running batch or a second
/// page. Without either it is SOLIDWORKS.
/// </summary>
public sealed class CadRouter : IDisposable
{
    public const string Header = "X-Cad";
    private const string Query = "cad";
    private const string Default = "solidworks";

    private readonly Dictionary<string, CadWorker> _workers;

    public CadRouter(IEnumerable<ICadAdapter> adapters) =>
        _workers = adapters.ToDictionary(a => a.Id, a => new CadWorker(a), StringComparer.OrdinalIgnoreCase);

    public IEnumerable<CadWorker> Systems => _workers.Values;

    /// <summary>For what is SOLIDWORKS' own, whichever system builds.</summary>
    public CadWorker SolidWorks => _workers[Default];

    public CadWorker For(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var id = context.Request.Headers[Header].ToString();
        if (id.Length == 0)
        {
            id = context.Request.Query[Query].ToString();
        }

        return _workers.TryGetValue(id.Length == 0 ? Default : id, out var worker)
            ? worker
            : throw new BadHttpRequestException($"Unknown CAD system '{id}'.");
    }

    public void Dispose()
    {
        foreach (var worker in _workers.Values)
        {
            worker.Dispose();
        }
    }
}
