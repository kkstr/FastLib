using FastenerStudio.Core.Library;
using FastenerStudio.Core.Pdm;

namespace FastenerStudio.App;

/// <summary>
/// PDM mode: whether it is on, whether it has what it needs, and the session the batch and save use. The vault
/// itself is PDMLite's, or one <see cref="EpdmVault"/> for the program's life.
/// </summary>
internal sealed class PdmService(UserSettingsStore store) : IDisposable
{
    /// <summary>
    /// Where PDMLite's installer puts its programs. FASTENERSTUDIO_PDMLITE_DIR names another folder, so that a test
    /// (tests\vault\run.ps1) uses programs and a vault of its own.
    /// </summary>
    private static readonly string PdmLiteFolder = Environment.GetEnvironmentVariable("FASTENERSTUDIO_PDMLITE_DIR") is { Length: > 0 } other
        ? other
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PDMLite");

    private readonly EpdmVault _vault = new();
    // Long, because a check-in may wait for SOLIDWORKS and for the upload of a large part.
    private readonly PdmLiteVault _pdmLite = new(PdmLiteVault.Programs(PdmLiteFolder, TimeSpan.FromMinutes(10)));

    /// <summary>Refuses a computer without PDMLite, or with one that would open a window where this program needs none.</summary>
    private static void RequirePdmLite()
    {
        if (!File.Exists(Path.Combine(PdmLiteFolder, PdmLiteVault.Helper)))
        {
            throw new VaultException("PDMLite is not installed on this computer.");
        }

        if (!PdmLiteVault.CanCheckInQuietly(File.ReadAllBytes(Path.Combine(PdmLiteFolder, PdmLiteVault.Menu))))
        {
            throw new VaultException("The PDMLite on this computer is too old to check parts in for FastLib. Install the newest one.");
        }
    }

    /// <summary>PDMLite, when it is the vault in use.</summary>
    public PdmLiteVault? PdmLite => store.Load().Pdm is { Enabled: true, UsesPdmLite: true } ? _pdmLite : null;

    /// <summary>
    /// Where PDMLite is set up, new parts go into its vault from the first start on. Done once: whoever switches it off,
    /// or uses another vault, keeps that.
    /// </summary>
    public void AdoptPdmLite()
    {
        if (store.Load().Pdm is { } pdm && (pdm.Enabled || pdm.System is not null || pdm.VaultName is not null))
        {
            return;
        }

        try
        {
            RequirePdmLite();
            Use(new PdmSettings(Enabled: true, System: PdmSettings.PdmLite));
        }
        catch (Exception ex) when (ex is VaultException or IOException or UnauthorizedAccessException)
        {
            // Not there, too old, or not set up yet: looked at again at the next start
        }
    }

    /// <summary>
    /// Keeps the settings. With PDMLite the folders to save in move into the vault, unless they are there already, and
    /// go back where they were when it is switched off.
    /// </summary>
    public PdmSettings Use(PdmSettings next)
    {
        var library = next is { Enabled: true, UsesPdmLite: true } ? LibraryPaths.InPdmLite(_pdmLite.Setup().Folder, next.LibraryFolder) : null;
        var root = library is null ? null : _pdmLite.Setup().Folder;
        return store.Change(s =>
        {
            var before = s.Pdm?.FoldersBefore;
            if (library is null)
            {
                return before is null
                    ? s with { Pdm = next with { FoldersBefore = null } }
                    : s with
                    {
                        Pdm = next with { FoldersBefore = null }, OutputFolder = before.Parts, BatchFolder = before.Batch,
                        ProfileFolder = before.Profiles, BearingFolder = before.Bearings,
                    };
            }

            var session = new PdmSession(_pdmLite, new PdmConfig("", root!, ""));
            string In(string? now, string folder) => now is not null && session.IsInsideVault(now) ? now : folder;
            return s with
            {
                Pdm = next with { FoldersBefore = before ?? new FoldersBefore(s.OutputFolder, s.BatchFolder, s.ProfileFolder, s.BearingFolder) },
                OutputFolder = In(s.OutputFolder, library.Parts), BatchFolder = In(s.BatchFolder, library.Parts),
                ProfileFolder = In(s.ProfileFolder, library.WeldmentProfiles), BearingFolder = In(s.BearingFolder, library.Bearings),
            };
        }).Pdm!;
    }

    /// <summary>PDM mode is switched on.</summary>
    public bool Enabled => store.Load().Pdm?.Enabled == true;

    /// <summary>The session to use, or null when PDM mode is off. When it is on but can't be used, <paramref name="problem"/> says why.</summary>
    public PdmSession? Session(out string? problem)
    {
        problem = null;
        if (store.Load().Pdm is not { Enabled: true } settings)
        {
            return null;
        }

        if (settings.UsesPdmLite)
        {
            return PdmLiteSession(settings, out problem);
        }

        if (Config(settings) is not { } config)
        {
            problem = "PDM mode is on but the vault name and the vault's local folder are not both set: fill them in under PDM at the top.";
            return null;
        }

        if (!Directory.Exists(config.VaultRoot))
        {
            problem = $"The vault's local folder ({config.VaultRoot}) does not exist on this computer.";
            return null;
        }

        try
        {
            _vault.Connect(config.VaultName);
        }
        catch (VaultException ex)
        {
            problem = ex.Message;
            return null;
        }

        return new PdmSession(_vault, config);
    }

    private PdmSession? PdmLiteSession(PdmSettings settings, out string? problem)
    {
        try
        {
            RequirePdmLite();
            var root = _pdmLite.Setup().Folder;
            _pdmLite.Connect("");
            problem = null;
            return new PdmSession(_pdmLite, new PdmConfig("PDMLite", root, Comment(settings)));
        }
        catch (Exception ex) when (ex is VaultException or IOException or UnauthorizedAccessException)
        {
            problem = ex.Message;
            return null;
        }
    }

    private static string Comment(PdmSettings settings) =>
        string.IsNullOrWhiteSpace(settings.CheckInComment) ? "FastLib" : settings.CheckInComment.Trim();

    /// <summary>
    /// Logs in with the saved vault name and says how it went. A vault folder left empty is filled in from the vault
    /// itself (its local view's folder), which is the auto-configure part.
    /// </summary>
    public VaultStatus Test()
    {
        if (store.Load().Pdm is { UsesPdmLite: true } lite)
        {
            return PdmLiteSession(lite, out var problem) is { } session
                ? _pdmLite.Connect("") with { Root = session.Config.VaultRoot }
                : new VaultStatus(false, problem ?? "PDMLite can't be used.");
        }

        if (store.Load().Pdm is not { } settings || string.IsNullOrWhiteSpace(settings.VaultName))
        {
            return new VaultStatus(false, "Set the vault name first.");
        }

        try
        {
            var status = _vault.Connect(settings.VaultName.Trim());
            if (string.IsNullOrWhiteSpace(settings.VaultRoot) && !string.IsNullOrWhiteSpace(status.Root))
            {
                store.Change(s => s with { Pdm = settings with { VaultRoot = status.Root } });
                return status with { Message = $"{status.Message} The vault's local folder was filled in." };
            }

            var root = settings.VaultRoot!.Trim().Trim('"');
            return Directory.Exists(root)
                ? status
                : status with { Message = $"{status.Message} But the local folder {root} does not exist here." };
        }
        catch (VaultException ex)
        {
            return new VaultStatus(false, ex.Message);
        }
    }

    /// <summary>What the vault says about one file (read-only), for checking the connection.</summary>
    public (VaultFileInfo? Info, string Message) Inspect(string path)
    {
        if (Session(out var problem) is not { } session)
        {
            return (null, problem ?? "PDM mode is off.");
        }

        try
        {
            var file = session.Begin(path);
            return file.Blocked is { } blocked && !file.Info.LockedByOther ? (null, blocked) : (file.Info, "");
        }
        catch (VaultException ex)
        {
            return (null, ex.Message);
        }
    }

    public void Dispose() => _vault.Dispose();

    private static PdmConfig? Config(PdmSettings settings) =>
        string.IsNullOrWhiteSpace(settings.VaultName) || string.IsNullOrWhiteSpace(settings.VaultRoot)
            ? null
            : new PdmConfig(settings.VaultName.Trim(), settings.VaultRoot.Trim().Trim('"'),
                Comment(settings),
                settings.PartNumberVariable, settings.DescriptionVariable, settings.MaterialVariable, settings.StandardVariable);
}
