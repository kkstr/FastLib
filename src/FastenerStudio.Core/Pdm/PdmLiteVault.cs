using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FastenerStudio.Core.Pdm;

/// <summary>What one of PDMLite's programs answered: its one line of JSON.</summary>
/// <param name="program">Which program, by its file name.</param>
/// <param name="arguments">Passed on as they are, without a shell.</param>
/// <param name="input">Given on standard input, or null.</param>
public delegate string PdmLiteRunner(string program, IReadOnlyList<string> arguments, string? input);

/// <summary>What a computer's PDMLite is set up for. Never the key: only PDMLite's own programs read that.</summary>
public sealed record PdmLiteSetup(string Server, string Folder);

/// <summary>
/// The PDMLite vault, through the programs its installer puts on the computer. They hold the sign-in and the rules for
/// local copies, so nothing here talks to the server or knows a password. Checking in goes through the program behind
/// PDMLite's Explorer menu, because that reads the open part and gives it its part number, weight and title block
/// exactly as a check-in by hand does.
/// </summary>
public sealed class PdmLiteVault(PdmLiteRunner run) : IVaultAdapter
{
    public const string Helper = "pdm-helper.exe";
    public const string Menu = "PdmLite.Menu.exe";

    /// <summary>Long, because a check-in may wait for SOLIDWORKS and for the upload of a large part.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

    public string Name => "PDMLite";

    public bool NamesAreUnique => true;

    public bool InspectsManyAtOnce => true;

    public bool AddsWhollyOrNotAtAll => true;

    /// <summary>The vault on this computer. The sign-in isn't looked at.</summary>
    public PdmLiteSetup Setup()
    {
        var answer = Ask(Helper, ["settings"]);
        return Text(answer, "folder") is { Length: > 0 } folder
            ? new PdmLiteSetup(Text(answer, "server") ?? "", folder)
            : throw new VaultException("PDMLite has no vault folder yet: open Settings from its icon by the clock.");
    }

    public VaultStatus Connect(string vaultName)
    {
        var session = Ask(Helper, ["session"]);
        if (!Is(session, "signed_in"))
        {
            throw new VaultException("You are signed out of PDMLite. Sign in with its icon by the clock.");
        }

        if (session?["reachable"] is not null && !Is(session, "reachable"))
        {
            throw new VaultException("The PDMLite server can't be reached.");
        }

        return new VaultStatus(true, $"Signed in to PDMLite as {Text(session, "user")}.", Name, Text(session, "folder"));
    }

    public VaultFileInfo Inspect(string path) => InspectAll([path])[0];

    public IReadOnlyList<VaultFileInfo> InspectAll(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (paths.Count == 0)
        {
            return [];
        }

        var rows = Ask(Helper, ["overview"], JsonSerializer.Serialize(paths)) as JsonArray;
        return rows?.Count == paths.Count
            ? [.. rows.Select((row, i) => Info(paths[i], row))]
            : throw new VaultException("PDMLite gave an unexpected answer about these files.");
    }

    public void CheckOut(string path) => Ask(Helper, ["check-out", "--", path]);

    /// <summary>PDMLite keeps a copy that has changed, but here that is only what is left of a save that failed.</summary>
    public void UndoCheckOut(string path)
    {
        if (Is(Ask(Helper, ["undo-check-out", "--", path]), "has_changes"))
        {
            PutBack(path);
        }
    }

    public void PutBack(string path)
    {
        try
        {
            File.Delete(path); // PDMLite never overwrites a copy with changes
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new VaultException(ex.Message, ex);
        }

        GetLatest(FileName(path));
    }

    /// <summary>The card is read from the part itself, so <paramref name="variables"/> aren't used. Nobody drew it, so PDMLite is
    /// asked not to fill in Drawn By. An older PDMLite fills it in all the same.</summary>
    public string? CheckIn(string path, IReadOnlyDictionary<string, string> variables, string comment)
    {
        var answer = Ask(Menu, ["--quiet", "check-in", path], new JsonObject { ["comment"] = comment, ["no_author"] = true }.ToJsonString());
        var number = Text(answer, "part_number");
        var notes = answer?["notes"] is JsonArray all ? all.Select(n => n?.ToString() ?? "").Where(n => n.Length > 0) : [];
        var said = string.Join(" ", (string[])[.. string.IsNullOrEmpty(number) ? [] : (string[])[$"Part number {number}."], .. notes]);
        return said.Length > 0 ? said : null;
    }

    public string? AddFile(string path, IReadOnlyDictionary<string, string> variables, string comment) => CheckIn(path, variables, comment);

    /// <summary>Puts the latest version of a file in the vault folder, and says where that is.</summary>
    public string GetLatest(string name) =>
        Text(Ask(Helper, ["open", "--", name]), "path") ?? throw new VaultException($"PDMLite didn't say where {name} is.");

    /// <summary>The data card's variables that parts have.</summary>
    public IReadOnlyList<CardVariable> Variables()
    {
        var rows = Api("GET", "/variables") as JsonArray ?? throw new VaultException("This PDMLite server has no variables yet.");
        return [.. rows.Where(r => !Is(r, "retired") && Texts(r, "applies_to").Contains("part")).Select(r =>
            new CardVariable(Text(r, "name") ?? "", Texts(r, "properties") is { Count: > 0 } all ? all : [Text(r, "property") ?? ""],
                Text(r, "source") ?? "property"))];
    }

    /// <summary>Makes a text variable for parts, read from the property of the same name. Only an administrator may.</summary>
    public void AddVariable(string property) => Api("POST", "/admin/variables", new JsonObject
    {
        ["name"] = property,
        ["type"] = "text",
        ["property"] = property,
        ["applies_to"] = new JsonArray("part"),
    });

    private JsonNode? Api(string method, string path, JsonNode? body = null)
    {
        var request = new JsonObject { ["method"] = method, ["path"] = path };
        if (body is not null)
        {
            request["body"] = body;
        }

        return Ask(Helper, ["api"], request.ToJsonString());
    }

    private static IReadOnlyList<string> Texts(JsonNode? node, string name) =>
        node is JsonObject o && o[name] is JsonArray all ? [.. all.Select(t => t?.ToString() ?? "").Where(t => t.Length > 0)] : [];

    /// <summary>
    /// Whether this copy of PDMLite can check in without a window. An older one would open a window and wait. The only
    /// thing that tells them apart is the option's name, which the program holds as text.
    /// </summary>
    public static bool CanCheckInQuietly(ReadOnlySpan<byte> menuProgram) => menuProgram.IndexOf(Encoding.Unicode.GetBytes("--quiet")) >= 0;

    /// <summary>Runs the programs in a folder, one at a time for each call, without a window.</summary>
    public static PdmLiteRunner Programs(string folder, TimeSpan timeout) => (program, arguments, input) =>
    {
        var start = new ProcessStartInfo(Path.Combine(folder, program))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardInputEncoding = new UTF8Encoding(false),
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start) ?? throw new VaultException($"{program} did not start.");
            var output = process.StandardOutput.ReadToEndAsync();
            try
            {
                process.StandardInput.Write(input ?? "");
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // It can refuse before it has read everything; its answer says why.
            }

            // Not stopped after that: it may be halfway through storing the file.
            return output.Wait(timeout)
                ? output.Result
                : throw new VaultException($"PDMLite did not answer in {timeout.TotalMinutes:0} minutes. It may still finish: look in the vault before trying again.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new VaultException($"PDMLite's {program} could not run: {ex.Message}", ex);
        }
    };

    private static VaultFileInfo Info(string path, JsonNode? row)
    {
        if (!Is(row, "in_vault"))
        {
            return VaultFileInfo.NotInVault;
        }

        var file = row!["file"];
        var name = Text(file, "name") ?? FileName(path);
        var state = Text(file, "state_name") ?? Text(file, "state");
        var number = Text(file, "part_number");
        var here = Is(row, "held_here");
        var by = file?["checkout"] is JsonObject checkout ? $"{Text(checkout, "user")} on {Text(checkout, "computer")}" : null;
        var elsewhere = Text(row, "expected");
        var renamed = !string.Equals(name, FileName(path), StringComparison.OrdinalIgnoreCase);
        var folder = Text(file, "folder") is { Length: > 0 } f ? f : "the top folder";
        string? refusal = null;
        if (Is(file, "deleted"))
        {
            refusal = $"{name} was deleted from the vault, which keeps its name. Bring it back in PDMLite, or use another name.";
        }
        else if (renamed)
        {
            refusal = $"The vault already has this part: it is called {name} now, in {folder}{Numbered(number)}. Use that one.";
        }
        else if (!string.IsNullOrEmpty(elsewhere))
        {
            refusal = $"The vault already has a file called {name} in {folder}{Numbered(number)}, and holds each name once. Use that one, or another name.";
        }
        else if (by is null && Text(file, "state_kind") is { } kind && kind != "editable")
        {
            refusal = $"{name} is {state} in the vault: start a new revision or a minor edit in PDMLite before replacing it.";
        }

        return new VaultFileInfo(true, by, here, state, file?["revision"]?.ToString())
        {
            Refusal = refusal,
            Elsewhere = renamed || string.IsNullOrEmpty(elsewhere) ? null : elsewhere,
            Folder = Text(file, "folder"),
            VaultName = name,
            // PDMLite knows a copy by its content: one that is none of the vault's versions has changes
            HasChanges = Is(row, "missing") ? false : row is JsonObject told && told.ContainsKey("local_version") ? told["local_version"] is null : null,
            PartNumber = number,
        };
    }

    /// <summary>These are always Windows paths, also where the core is tested on Linux.</summary>
    private static string FileName(string path) => path[(path.LastIndexOfAny(['\\', '/']) + 1)..];

    private static string Numbered(string? number) => string.IsNullOrEmpty(number) ? "" : $", as {number}";

    private JsonNode? Ask(string program, IReadOnlyList<string> arguments, string? input = null)
    {
        var output = run(program, arguments, input);
        JsonObject? answer = null;
        try
        {
            answer = JsonNode.Parse(output) as JsonObject;
        }
        catch (JsonException)
        {
            // Said below, together with an answer of another kind.
        }

        if (answer is null)
        {
            throw new VaultException("PDMLite stopped without an answer.");
        }

        return answer.ContainsKey("error")
            ? throw new VaultException(Is(answer, "signed_out")
                ? "You are signed out of PDMLite. Sign in with its icon by the clock."
                : $"{Text(answer, "error")}")
            : answer["ok"];
    }

    private static string? Text(JsonNode? node, string name) => node is JsonObject o && o[name] is JsonValue v ? v.ToString() : null;

    private static bool Is(JsonNode? node, string name) => node is JsonObject o && o[name] is JsonValue v && v.TryGetValue<bool>(out var yes) && yes;
}
