using FastenerStudio.Core.Pdm;

namespace FastenerStudio.App;

/// <summary>
/// PDM mode: whether it is on, whether it has what it needs, and the session the batch and save use. The vault
/// itself is one <see cref="EpdmVault"/> for the program's life.
/// </summary>
internal sealed class PdmService(UserSettingsStore store) : IDisposable
{
    private readonly EpdmVault _vault = new();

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

    /// <summary>
    /// Logs in with the saved vault name and says how it went. A vault folder left empty is filled in from the vault
    /// itself (its local view's folder), which is the auto-configure part.
    /// </summary>
    public VaultStatus Test()
    {
        if (store.Load().Pdm is not { } settings || string.IsNullOrWhiteSpace(settings.VaultName))
        {
            return new VaultStatus(false, "Set the vault name first.");
        }

        try
        {
            var status = _vault.Connect(settings.VaultName.Trim());
            if (string.IsNullOrWhiteSpace(settings.VaultRoot) && !string.IsNullOrWhiteSpace(status.Root))
            {
                store.Save(store.Load() with { Pdm = settings with { VaultRoot = status.Root } });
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
                string.IsNullOrWhiteSpace(settings.CheckInComment) ? "FastLib" : settings.CheckInComment.Trim(),
                settings.PartNumberVariable, settings.DescriptionVariable, settings.MaterialVariable, settings.StandardVariable);
}
