using System.Text.Json;

namespace FastenerStudio.App;

/// <summary>Per-user choices remembered between runs.</summary>
public sealed record UserSettings(string? OutputFolder = null, string? BatchFolder = null, string? ProfileFolder = null,
    string? BearingFolder = null, string? Look = null, bool StartupDefaulted = false,
    PdmSettings? Pdm = null, bool LibraryInProgram = false,
    bool AutoSave = false);

/// <summary>
/// The PDM vault mode (the top bar's PDM menu). Only stored for now: none of the vault features exist yet, see
/// docs/pdm-features.md. Paths here are the owner's own and are not used until a feature needs them.
/// </summary>
public sealed record PdmSettings(bool Enabled = false, string? VaultName = null, string? VaultRoot = null,
    string? LibraryFolder = null, string? CheckInComment = null, string? PartNumberVariable = null,
    string? DescriptionVariable = null, string? MaterialVariable = null, string? StandardVariable = null,
    string? StateStandard = null, string? StateCustom = null);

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
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                return new UserSettings(); // a broken settings file must never stop the app
            }
        }
    }

    public void Save(UserSettings settings)
    {
        lock (_lock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(settings, Json));
        }
    }
}
