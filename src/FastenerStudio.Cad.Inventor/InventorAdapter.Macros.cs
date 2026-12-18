using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Macros;
using FastenerStudio.Cad.Inventor.Macros;

namespace FastenerStudio.Cad.Inventor;

public sealed partial class InventorAdapter
{
    public IReadOnlyList<NativeMacro> NativeMacros => [.. InventorMacros.All.Select(m => m.Info)];

    /// <summary>Runs one of the ported macros on what is open, without Inventor asking anything of the user.</summary>
    public string RunNativeMacro(string id, IReadOnlyDictionary<string, string> values, Action<nint> toFront) => Session("run macro", () =>
    {
        var macro = InventorMacros.Find(id) ?? throw new CadException("run macro", "There is no such macro.");
        var app = Attach(startIfNotRunning: false) ?? throw new CadException("run macro", "Inventor is not running. Connect first.");
        toFront(app.MainFrameHWND);
        var silent = app.SilentOperation;
        try
        {
            app.SilentOperation = true;
            return macro.Run(new MacroContext(app, values));
        }
        catch (MacroException ex)
        {
            throw new CadException("run macro", ex.Message);
        }
        finally
        {
            app.SilentOperation = silent;
        }
    });
}
