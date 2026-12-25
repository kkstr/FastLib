using System.Text.Json;
using System.Text.Json.Serialization;

namespace FastenerStudio.App;

/// <summary>Per-user choices remembered between runs.</summary>
public sealed record UserSettings(string? OutputFolder = null, string? BatchFolder = null, string? ProfileFolder = null,
    string? BearingFolder = null, string? Look = null, bool StartupDefaulted = false,
    PdmSettings? Pdm = null, bool LibraryInProgram = false,
    bool AutoSave = false)
{
    /// <summary>With PDMLite: the folder of each tab in the vault, by the page's name for the tab. Worked out for the page, never stored.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, string>? TabFolders { get; init; }
}

/// <summary>
/// The PDM vault mode (the top bar's PDM menu); docs/pdm-features.md says what it does.
/// </summary>
/// <param name="System">Which vault: <see cref="PdmLite"/> or <see cref="SolidWorksPdm"/>. Null in settings from before
/// there was a choice, which meant SOLIDWORKS PDM.</param>
public sealed record PdmSettings(bool Enabled = false, string? VaultName = null, string? VaultRoot = null,
    string? LibraryFolder = null, string? CheckInComment = null, string? PartNumberVariable = null,
    string? DescriptionVariable = null, string? MaterialVariable = null, string? StandardVariable = null,
    string? StateStandard = null, string? StateCustom = null, string? System = null,
    FoldersBefore? FoldersBefore = null)
{
    public const string PdmLite = "pdmlite";
    public const string SolidWorksPdm = "solidworks";

    public bool UsesPdmLite => System == PdmLite;
}

/// <summary>The folders to save in from before a vault took them over. Only read: until 2026-12-25 the settings kept the vault's
/// folders in their place.</summary>
public sealed record FoldersBefore(string? Parts, string? Batch, string? Profiles, string? Bearings);

/// <summary>
/// Stores <see cref="UserSettings"/> in %APPDATA%\FastLib\settings.json. Kept on the server because
/// the page's origin (random free port) changes every run, so browser storage would be lost.
/// Set FASTENERSTUDIO_SETTINGS_DIR to use another folder (tests must, so they never touch real settings).
/// </summary>
public sealed class UserSettingsStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string _path;
    private readonly Lock _lock = new();

    public UserSettingsStore()
        : this(Path.Combine(
            Environment.GetEnvironmentVariable("FASTENERSTUDIO_SETTINGS_DIR") is { Length: > 0 } dir
                ? dir
                : DefaultFolder(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)),
            "settings.json"))
    {
    }

    /// <summary>%APPDATA%\FastLib. The folder kept under the program's first name is moved there once.</summary>
    private static string DefaultFolder(string appData)
    {
        var folder = Path.Combine(appData, "FastLib");
        var earlier = Path.Combine(appData, "FastenerStudio");
        if (!Directory.Exists(folder) && Directory.Exists(earlier))
        {
            try
            {
                Directory.Move(earlier, folder);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return earlier;
            }
        }

        return folder;
    }

    public UserSettingsStore(string path) => _path = path;

    /// <summary>Where the settings, and the owner's other files, are kept.</summary>
    public string Folder => Path.GetDirectoryName(_path)!;

    public UserSettings Load()
    {
        lock (_lock)
        {
            try
            {
                return File.Exists(_path)
                    ? JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(_path)) ?? new UserSettings()
                    : new UserSettings();
            }
            catch (JsonException)
            {
                // A broken settings file must never stop the app, and is kept for whoever wants to mend it.
                try
                {
                    File.Copy(_path, _path + ".damaged", overwrite: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Nothing more to do for it
                }

                return new UserSettings();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return new UserSettings();
            }
        }
    }

    public void Save(UserSettings settings)
    {
        lock (_lock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            // Beside it first, so that being cut off halfway never leaves half a file.
            var next = _path + ".new";
            File.WriteAllText(next, JsonSerializer.Serialize(settings, Json));
            File.Move(next, _path, overwrite: true);
        }
    }

    /// <summary>Changes some of the settings, with nothing else able to write in between.</summary>
    public UserSettings Change(Func<UserSettings, UserSettings> change)
    {
        lock (_lock)
        {
            var changed = change(Load());
            Save(changed);
            return changed;
        }
    }
}
