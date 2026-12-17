using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using FastenerStudio.Core.Cad;

namespace FastenerStudio.Cad.SolidWorks;

// Running a macro of the library. What it does then is the macro's own business.
public sealed partial class SolidWorksAdapter
{
    public bool SupportsMacros => true;

    public void RunMacro(string path, Action<nint> toFront) => Session("run macro", () =>
    {
        ArgumentNullException.ThrowIfNull(toFront);
        var app = Attach(startIfNotRunning: false)
            ?? throw new CadException("run macro", NotRunningMessage());
        // A macro asks and tells through SOLIDWORKS' own windows, which the browser would hide
        if (app.Frame() is IFrame frame)
        {
            toFront(frame.GetHWnd());
        }

        // A text (.swb) macro has one module, which needs no naming
        if (!app.RunMacro2(path, "", "main", (int)swRunMacroOption_e.swRunMacroUnloadAfterRun, out var error))
        {
            throw new CadException("run macro", "SOLIDWORKS could not start the macro"
                + (error == 0 ? ". It may need a library that this computer doesn't have." : $" (error {error})."));
        }

        return true;
    });
}
