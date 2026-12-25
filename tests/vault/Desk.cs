// Helps run.ps1. C# 5, because Windows PowerShell compiles it.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace FastLibTest
{
    /// <summary>
    /// A Windows desktop that nobody sees. Programs started on it show their windows there, not on the screen, and so do the
    /// programs that those start. SOLIDWORKS can only be found by programs on the same desktop.
    /// </summary>
    public static class Desk
    {
        const string Name = "FastLibTest";
        static IntPtr _desk;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Startup
        {
            public int Size;
            public string Reserved, Desktop, Title;
            public int X, Y, Width, Height, CharsX, CharsY, Fill, Flags;
            public short Show, ReservedSize;
            public IntPtr ReservedData, Input, Output, Error;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Started { public IntPtr Process, Thread; public int ProcessId, ThreadId; }

        delegate bool Visit(IntPtr window, IntPtr parameter);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateProcess(string program, StringBuilder line, IntPtr process, IntPtr thread, bool inherit, uint flags,
            IntPtr environment, string folder, ref Startup startup, out Started started);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);
        [DllImport("user32.dll")]
        static extern bool EnumDesktopWindows(IntPtr desk, Visit visit, IntPtr parameter);
        [DllImport("user32.dll")]
        static extern bool EnumChildWindows(IntPtr window, Visit visit, IntPtr parameter);
        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowText(IntPtr window, StringBuilder text, int size);

        /// <summary>Starts a program there, with this process's environment, and returns its process id.</summary>
        public static int Start(string program, string arguments)
        {
            const uint Everything = 0x10000000, NoConsoleWindow = 0x08000000;
            // Kept open until this process ends: the desktop goes with its last user.
            if (_desk == IntPtr.Zero) _desk = CreateDesktop(Name, IntPtr.Zero, IntPtr.Zero, 0, Everything, IntPtr.Zero);
            if (_desk == IntPtr.Zero) throw new Win32Exception();
            Startup startup = new Startup { Desktop = @"WinSta0\" + Name };
            startup.Size = Marshal.SizeOf(startup);
            Started started;
            if (!CreateProcess(program, new StringBuilder("\"" + program + "\" " + arguments), IntPtr.Zero, IntPtr.Zero, false, NoConsoleWindow,
                IntPtr.Zero, System.IO.Path.GetDirectoryName(program), ref startup, out started)) throw new Win32Exception();
            CloseHandle(started.Thread);
            CloseHandle(started.Process);
            return started.ProcessId;
        }

        /// <summary>What is shown on this program's own desktop, for when something waits for an answer.</summary>
        public static string[] Windows()
        {
            List<string> found = new List<string>();
            EnumDesktopWindows(IntPtr.Zero, delegate(IntPtr window, IntPtr parameter)
            {
                if (!IsWindowVisible(window) || Text(window) == "") return true;
                List<string> inside = new List<string>();
                EnumChildWindows(window, delegate(IntPtr child, IntPtr p)
                {
                    if (IsWindowVisible(child) && Text(child) != "" && inside.Count < 12) inside.Add(Text(child));
                    return true;
                }, IntPtr.Zero);
                found.Add(Text(window) + " [" + string.Join(" | ", inside.ToArray()) + "]");
                return true;
            }, IntPtr.Zero);
            return found.ToArray();
        }

        static string Text(IntPtr window)
        {
            StringBuilder text = new StringBuilder(300);
            GetWindowText(window, text, text.Capacity);
            return text.ToString();
        }
    }

    /// <summary>The SOLIDWORKS that the test started, and no other.</summary>
    public static class Sw
    {
        static ISldWorks App(int processId)
        {
            ISldWorks app;
            try { app = (ISldWorks)Marshal.GetActiveObject("SldWorks.Application"); }
            catch (COMException) { return null; }
            if (app.GetProcessID() != processId) throw new InvalidOperationException("That is another SOLIDWORKS.");
            return app;
        }

        public static bool Ready(int processId)
        {
            ISldWorks app = App(processId);
            return app != null && app.StartupProcessCompleted;
        }

        static IModelDoc2 Open(ISldWorks app, string path)
        {
            const int Part = 1, SilentReadOnly = 3;
            int errors = 0, warnings = 0;
            IModelDoc2 doc = (IModelDoc2)app.OpenDoc6(path, Part, SilentReadOnly, "", ref errors, ref warnings);
            if (doc == null) throw new InvalidOperationException("SOLIDWORKS could not open " + path + " (" + errors + ").");
            return doc;
        }

        /// <summary>The file's own properties as SOLIDWORKS shows them, read from the file on the disk.</summary>
        public static Dictionary<string, string> Properties(int processId, string path)
        {
            ISldWorks app = App(processId);
            app.CloseDoc(System.IO.Path.GetFileName(path));
            IModelDoc2 doc = Open(app, path);
            try
            {
                Dictionary<string, string> all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                CustomPropertyManager properties = doc.Extension.get_CustomPropertyManager("");
                object names = properties.GetNames();
                foreach (string name in names as string[] ?? new string[0])
                {
                    string raw, shown;
                    bool resolved, linked;
                    properties.Get6(name, false, out raw, out shown, out resolved, out linked);
                    all[name] = shown;
                }
                return all;
            }
            finally { app.CloseDoc(doc.GetTitle()); }
        }

        public static void Show(int processId, string path) { Open(App(processId), path); }

        public static string[] Titles(int processId)
        {
            List<string> titles = new List<string>();
            foreach (object doc in App(processId).GetDocuments() as object[] ?? new object[0]) titles.Add(((IModelDoc2)doc).GetTitle());
            return titles.ToArray();
        }

        /// <summary>SOLIDWORKS' list of folders for the Design Library, or for weldment profiles.</summary>
        public static string Folders(int processId, bool profiles)
        {
            return App(processId).GetUserPreferenceStringValue((int)(profiles ? swUserPreferenceStringValue_e.swFileLocationsWeldmentProfiles
                : swUserPreferenceStringValue_e.swFileLocationsDesignLibrary));
        }

        /// <summary>Opens the Design Library beside the graphics, where the folders and their parts are read.</summary>
        public static bool ShowLibrary(int processId)
        {
            ISldWorks app = App(processId);
            bool shown = app.ActivateTaskPane((int)swTaskPaneTab_e.swDesignLibrary);
            app.RefreshTaskpaneContent();
            return shown;
        }

        /// <summary>Puts a part in a new assembly, as dragging it from the Design Library does, and says which file the
        /// assembly uses, or why there is none.</summary>
        public static string Insert(int processId, string path)
        {
            ISldWorks app = App(processId);
            int errors = 0, warnings = 0;
            IModelDoc2 part = (IModelDoc2)app.OpenDoc6(path, 1, 1, "", ref errors, ref warnings);
            if (part == null) return "error " + errors;
            string template = app.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplateAssembly);
            IModelDoc2 doc = (IModelDoc2)app.NewDocument(template, 0, 0, 0);
            if (doc == null) return "no assembly from " + template;
            Component2 one = ((IAssemblyDoc)doc).AddComponent5(path, 0, "", false, "", 0, 0, 0);
            return one == null ? "not inserted" : one.GetPathName();
        }

        /// <summary>The volume in mm3 of a 100 mm structural member of a profile, or 0.</summary>
        public static double Member(int processId, string path)
        {
            ISldWorks app = App(processId);
            IModelDoc2 doc = (IModelDoc2)app.NewDocument(app.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart), 0, 0, 0);
            doc.SketchManager.Insert3DSketch(true);
            object line = doc.SketchManager.CreateLine(0, 0, 0, 0.1, 0, 0);
            doc.SketchManager.Insert3DSketch(true);
            doc.ClearSelection2(true);
            doc.FeatureManager.InsertWeldmentFeature();
            StructuralMemberGroup group = (StructuralMemberGroup)doc.FeatureManager.CreateStructuralMemberGroup();
            group.Segments = new DispatchWrapper[] { new DispatchWrapper(line) };
            object member = doc.FeatureManager.InsertStructuralWeldment5(path, 1, false, new DispatchWrapper[] { new DispatchWrapper(group) }, "");
            if (member == null) return 0;
            object[] bodies = (object[])((IPartDoc)doc).GetBodies2(0, false);
            return bodies == null ? 0 : ((double[])((IBody2)bodies[0]).GetMassProperties(1))[3] * 1e9;
        }

        public static void CloseAll(int processId) { App(processId).CloseAllDocuments(true); }

        public static void Exit(int processId)
        {
            ISldWorks app = App(processId);
            if (app == null) return;
            app.CloseAllDocuments(true);
            app.ExitApp();
        }
    }
}
