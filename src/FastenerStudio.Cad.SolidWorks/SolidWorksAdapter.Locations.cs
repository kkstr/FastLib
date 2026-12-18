using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Library;
using SolidWorks.Interop.swconst;

namespace FastenerStudio.Cad.SolidWorks;

// SOLIDWORKS' File Locations (Tools > Options > System Options > File Locations): lists of folders, kept as one
// text with ';' between them. Only the list asked for is read or written.
public sealed partial class SolidWorksAdapter
{
    public IReadOnlyList<string> GetFileLocation(string key) => Session("read file locations", () =>
    {
        var app = Attach(startIfNotRunning: false) ?? throw new CadException("read file locations", NotRunningMessage());
        return FileLocations.Split(app.GetUserPreferenceStringValue(Location(key)));
    });

    public void SetFileLocation(string key, IReadOnlyList<string> folders) => Session("set file locations", () =>
    {
        ArgumentNullException.ThrowIfNull(folders);
        var app = Attach(startIfNotRunning: false) ?? throw new CadException("set file locations", NotRunningMessage());
        if (!app.SetUserPreferenceStringValue(Location(key), FileLocations.Join(folders)))
        {
            throw new CadException("set file locations", "SOLIDWORKS did not accept the new folders (the setting may be locked by an administrator).");
        }

        return 0;
    });

    // The Design Library pane lists its folders when it is opened; this asks the task pane to read them again.
    public void RefreshLibraries()
    {
        try
        {
            Session("refresh libraries", () =>
            {
                Attach(startIfNotRunning: false)?.RefreshTaskpaneContent();
                return 0;
            });
        }
        catch (Exception ex) when (ex is CadException or System.Runtime.InteropServices.COMException)
        {
            // the pane stays as it was
        }
    }

    private static int Location(string key) => key switch
    {
        FileLocations.DesignLibrary => (int)swUserPreferenceStringValue_e.swFileLocationsDesignLibrary,
        FileLocations.WeldmentProfiles => (int)swUserPreferenceStringValue_e.swFileLocationsWeldmentProfiles,
        _ => throw new CadException("file locations", $"FastLib does not set '{key}' in SOLIDWORKS."),
    };
}
