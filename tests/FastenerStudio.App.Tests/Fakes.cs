using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Library;
using FastenerStudio.Core.Pdm;
using FastenerStudio.Core.Preview;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.App.Tests;

/// <summary>Stands in for SOLIDWORKS: its lists of folders, and documents that measure as expected and are saved as text.</summary>
internal sealed class FakeCad : ICadAdapter
{
    private int _built;
    private ExpectedSketch? _sketch;

    public string Name => "SOLIDWORKS";

    public Dictionary<string, IReadOnlyList<string>> Lists { get; } = [];

    public HashSet<string> Open { get; } = [];

    public bool Closed { get; set; }

    /// <summary>Stops in the middle of a save, with half a file written.</summary>
    public bool DiesSaving { get; set; }

    public bool MembersFail { get; set; }

    /// <summary>Runs in the middle of every build.</summary>
    public Action? Building { get; set; }

    private void Alive()
    {
        if (Closed)
        {
            throw new CadException("attach", "SOLIDWORKS is not running.");
        }
    }

    public CadConnectionInfo GetStatus() => new(!Closed, Name, "test", "");

    public CadConnectionInfo Connect() => GetStatus();

    public IReadOnlyList<string> GetFileLocation(string key)
    {
        Alive();
        return Lists[key];
    }

    public void SetFileLocation(string key, IReadOnlyList<string> folders)
    {
        Alive();
        Lists[key] = [.. folders];
    }

    public CadBuildResult Build(PartRecipe recipe)
    {
        Alive();
        Building?.Invoke();
        var title = $"Part{++_built}";
        Open.Add(title);
        if (recipe.ExpectedSketch is { } sketch)
        {
            _sketch = sketch;
            return new(title, null, [], []) { Sketch = new MeasuredSketch(sketch.Curves, sketch.LengthMm, sketch.ConstructionLengthMm) };
        }

        var expected = recipe.Expected!;
        return new(title, new MeasuredGeometry(expected.VolumeMm3 ?? 1, expected.BoundsMm, expected.Bodies, expected.Bodies), [], []);
    }

    public CadSaveResult Save(string documentTitle, string path, bool overwrite)
    {
        if (File.Exists(path) && !overwrite)
        {
            return new(CadSaveStatus.Exists, "There is one already.");
        }

        if (DiesSaving)
        {
            File.WriteAllText(path, "half");
            throw new CadException("save", "SOLIDWORKS stopped.");
        }

        File.WriteAllText(path, $"made {Guid.NewGuid()}");
        return new(CadSaveStatus.Saved, "Saved", path, documentTitle);
    }

    public bool IsOpen(string path) => false;

    public void Close(string documentTitle) => Open.Remove(documentTitle);

    public CadMemberTest TestWeldmentProfile(string path) =>
        new(_sketch!.AreaMm2 * CadMemberTest.LengthMm * (MembersFail ? 2 : 1), null);

    public PreviewMesh GetMesh(string documentTitle) => throw new NotSupportedException();
}

/// <summary>Stands in for PDMLite's programs: they answer as the real ones do, over files kept in memory.</summary>
internal sealed class FakePdmLite(string root)
{
    private sealed class Held
    {
        public required string Folder { get; init; }

        public required List<byte[]> Versions { get; init; }

        public bool Out { get; set; }
    }

    private readonly Dictionary<string, Held> _files = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The next check-in says this instead.</summary>
    public string? CheckInFails { get; set; }

    /// <summary>Nothing about the vault can be asked.</summary>
    public bool Away { get; set; }

    public int Versions(string name) => _files.TryGetValue(name, out var file) ? file.Versions.Count : 0;

    public string Latest(string name) => System.Text.Encoding.UTF8.GetString(_files[name].Versions[^1]);

    public bool IsOut(string name) => _files[name].Out;

    public string Run(string program, IReadOnlyList<string> arguments, string? input)
    {
        if (Away)
        {
            return """{"error":"The server is gone"}""";
        }

        try
        {
            return new JsonObject { ["ok"] = Answer(arguments, input) }.ToJsonString();
        }
        catch (InvalidOperationException ex)
        {
            return new JsonObject { ["error"] = ex.Message }.ToJsonString();
        }
    }

    private JsonNode? Answer(IReadOnlyList<string> arguments, string? input)
    {
        var path = arguments[^1];
        var name = Path.GetFileName(path);
        switch (arguments[0])
        {
            case "settings":
                return new JsonObject { ["server"] = "http://test", ["folder"] = root };
            case "session":
                return new JsonObject { ["signed_in"] = true, ["reachable"] = true, ["user"] = "tester", ["folder"] = root };
            case "overview":
                return new JsonArray([.. JsonSerializer.Deserialize<string[]>(input!)!.Select(Row)]);
            case "check-out":
                if (Changed(path))
                {
                    throw new InvalidOperationException($"{path} has changes that are not in the vault. Move it somewhere else first");
                }

                _files[name].Out = true;
                Place(name);
                return new JsonObject();
            case "undo-check-out":
                var changed = Changed(path);
                _files[name].Out = false;
                if (!changed)
                {
                    File.SetAttributes(path, FileAttributes.ReadOnly);
                }

                return new JsonObject { ["has_changes"] = changed };
            case "open":
                if (Changed(path))
                {
                    throw new InvalidOperationException($"{path} has changes that are not in the vault. Move it somewhere else first");
                }

                Place(name);
                return new JsonObject { ["path"] = Local(name) };
            case "--quiet":
                if (CheckInFails is { } why)
                {
                    CheckInFails = null;
                    throw new InvalidOperationException(why);
                }

                if (!_files.TryGetValue(name, out var file))
                {
                    _files[name] = file = new Held { Folder = Path.GetDirectoryName(path)!, Versions = [] };
                }

                file.Versions.Add(File.ReadAllBytes(path));
                file.Out = false;
                File.SetAttributes(path, FileAttributes.ReadOnly);
                return new JsonObject { ["part_number"] = "P-00001", ["notes"] = new JsonArray() };
            default:
                throw new InvalidOperationException($"Not known here: {arguments[0]}");
        }
    }

    private string Local(string name) => Path.Combine(_files[name].Folder, name);

    private void Place(string name)
    {
        var path = Local(name);
        if (File.Exists(path))
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }

        File.WriteAllBytes(path, _files[name].Versions[^1]);
        File.SetAttributes(path, _files[name].Out ? FileAttributes.Normal : FileAttributes.ReadOnly);
    }

    private int? Version(string path)
    {
        var sum = SHA256.HashData(File.ReadAllBytes(path));
        var at = _files[Path.GetFileName(path)].Versions.FindLastIndex(v => SHA256.HashData(v).SequenceEqual(sum));
        return at < 0 ? null : at + 1;
    }

    private bool Changed(string path) => File.Exists(Local(Path.GetFileName(path))) && Version(Local(Path.GetFileName(path))) is null;

    private JsonObject Row(string path)
    {
        var name = Path.GetFileName(path);
        if (!_files.TryGetValue(name, out var file))
        {
            return new JsonObject { ["in_vault"] = false, ["missing"] = !File.Exists(path) };
        }

        return new JsonObject
        {
            ["in_vault"] = true,
            ["missing"] = !File.Exists(path),
            ["held_here"] = file.Out,
            ["local_version"] = File.Exists(path) ? Version(path) : null,
            ["expected"] = Local(name) == path ? null : Local(name),
            ["file"] = new JsonObject
            {
                ["name"] = name, ["state_name"] = "In Work", ["state_kind"] = "editable", ["part_number"] = "P-00001",
                ["folder"] = Path.GetRelativePath(root, file.Folder).Replace('\\', '/'),
                ["checkout"] = file.Out ? new JsonObject { ["user"] = "tester", ["computer"] = "test-pc" } : null,
            },
        };
    }

    /// <summary>Takes a file out as somebody does in PDMLite, and changes it.</summary>
    public void TakeOutAndChange(string name, string? content)
    {
        Answer(["check-out", "--", Local(name)], null);
        if (content is not null)
        {
            File.WriteAllText(Local(name), content);
        }
    }
}

/// <summary>FastLib's own API on a port of this computer, with settings, a vault folder and a SOLIDWORKS of its own.</summary>
internal sealed class Host : IAsyncDisposable
{
    private readonly WebApplication _app;

    private Host(string root)
    {
        Root = root;
        Vault = new FakePdmLite(Path.Combine(root, "vault"));
        Cad.Lists[FileLocations.DesignLibrary] = [Folder("sw/Design Library"), Folder("own")];
        Cad.Lists[FileLocations.WeldmentProfiles] = [Folder("sw/weldment profiles")];
        Folder("vault");
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddLocalOnly();
        builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(30));
        builder.Services.AddSingleton<ICadAdapter>(Cad);
        builder.Services.AddSingleton<CadRouter>();
        builder.Services.AddSingleton<BatchService>();
        builder.Services.AddHostedService(services => services.GetRequiredService<BatchService>());
        builder.Services.AddSingleton(new UserSettingsStore(Path.Combine(root, "settings", "settings.json")));
        builder.Services.AddSingleton<PdmLiteRunner>(Vault.Run);
        builder.Services.AddSingleton<PdmService>();
        builder.Services.AddProblemDetails();
        builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
        _app = builder.Build();
        _app.UseLocalOnly();
        var api = _app.MapGroup("/api");
        api.MapCad();
        api.MapSettings();
        api.MapLibrary();
        api.MapFasteners();
        api.MapProfiles();
    }

    public string Root { get; }

    public FakeCad Cad { get; } = new();

    public FakePdmLite Vault { get; }

    public HttpClient Http { get; private set; } = null!;

    public string Bolts => Path.Combine(Root, "vault", "Hardware", "Bolts & Screws");

    public string Backup => Path.Combine(Root, "settings", "library-backup-vault.json");

    public string BackupWithoutVault => Path.Combine(Root, "settings", "library-backup.json");

    public static async Task<Host> Start(bool vault = true)
    {
        var host = new Host(Directory.CreateTempSubdirectory("fsapp").FullName);
        await host._app.StartAsync();
        host.Http = new HttpClient { BaseAddress = new Uri(host._app.Urls.Single()) };
        if (vault)
        {
            await host.Switch(true);
        }

        return host;
    }

    public string Folder(string name) => Directory.CreateDirectory(Path.Combine(Root, name)).FullName;

    public Task<JsonNode> Switch(bool on) => Post("/settings/pdm", new { enabled = on, system = "pdmlite" });

    public Task Stop() => _app.StopAsync();

    public async Task<JsonNode> Get(string path)
    {
        using var answer = await Http.GetAsync(new Uri("/api" + path, UriKind.Relative));
        return await Read(answer, 200);
    }

    public async Task<JsonNode> Post(string path, object body, int status = 200)
    {
        using var content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
        using var answer = await Http.PostAsync(new Uri("/api" + path, UriKind.Relative), content);
        return await Read(answer, status);
    }

    private static async Task<JsonNode> Read(HttpResponseMessage answer, int status)
    {
        var text = await answer.Content.ReadAsStringAsync();
        Assert.True((int)answer.StatusCode == status, $"{answer.RequestMessage!.RequestUri}: {(int)answer.StatusCode} {text}");
        return JsonNode.Parse(text)!;
    }

    /// <summary>Builds the bolt and saves it, as the page's Save box does.</summary>
    public async Task<(JsonNode Answer, string Name)> SaveBolt(bool overwrite = false, int status = 200, bool checkIn = true)
    {
        var part = await Post("/fasteners/build", new { typeId = "iso4014", size = "M10", length = 60, grade = "8.8" });
        var name = (string)part["fileName"]!;
        return (await Post("/cad/save", new { documentTitle = (string)part["document"]!, folder = Bolts, fileName = name, overwrite, checkIn }, status), name);
    }

    /// <summary>Waits for something that another thread does.</summary>
    public static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 1000 && !done(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(done());
    }

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();
        await _app.DisposeAsync();
        foreach (var file in Directory.GetFiles(Root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Root, recursive: true);
    }
}
