// Stands in for PdmLite.Menu.exe in one case of cases.ps1: the server goes away at the moment that a part is saved and is to
// be checked in. C# 5, because Windows PowerShell's compiler builds it. FastLib looks for this text in it: --quiet
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;

static class Halfway
{
    const string Known = "--quiet";

    static int Main(string[] args)
    {
        string folder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), server = Path.Combine(folder, "server.txt");
        if (args.Length == 0 || args[0] != Known) return 2;
        if (File.Exists(server))
        {
            using (Process process = Process.GetProcessById(int.Parse(File.ReadAllText(server)))) { process.Kill(); process.WaitForExit(); }
            File.Delete(server);
        }
        // Standard input and output are passed on as they are.
        ProcessStartInfo start = new ProcessStartInfo(Path.Combine(folder, "Real.Menu.exe"), string.Join(" ", args.Select(a => "\"" + a + "\"")));
        start.UseShellExecute = false;
        using (Process real = Process.Start(start)) { real.WaitForExit(); return real.ExitCode; }
    }
}
