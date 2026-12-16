using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace FastenerStudio.Cad.SolidWorks;

/// <summary>
/// Marshal.GetActiveObject is not available in modern .NET; this is the same call made directly.
/// </summary>
internal static partial class ComInterop
{
    private const int MkEUnavailable = unchecked((int)0x800401E3);

    /// <summary>The running instance registered for <paramref name="progId"/>, or null if none is running.</summary>
    public static object? GetActiveObject(string progId)
    {
        Marshal.ThrowExceptionForHR(NativeMethods.CLSIDFromProgID(progId, out var clsid));
        var hr = NativeMethods.GetActiveObject(ref clsid, IntPtr.Zero, out var instance);
        if (hr == MkEUnavailable)
        {
            return null;
        }

        Marshal.ThrowExceptionForHR(hr);
        return instance;
    }

    /// <summary>The object registered in the Running Object Table under exactly this name, or null.</summary>
    public static object? GetRunningObject(string displayName)
    {
        Marshal.ThrowExceptionForHR(NativeMethods.GetRunningObjectTable(0, out var table));
        Marshal.ThrowExceptionForHR(NativeMethods.CreateBindCtx(0, out var context));
        table.EnumRunning(out var monikers);
        var current = new IMoniker[1];
        while (monikers.Next(1, current, IntPtr.Zero) == 0)
        {
            try
            {
                current[0].GetDisplayName(context, null!, out var name);
                if (string.Equals(name, displayName, StringComparison.OrdinalIgnoreCase))
                {
                    return table.GetObject(current[0], out var found) == 0 ? found : null;
                }
            }
            catch (COMException)
            {
                // Some other program's entry that can't be named: skip it.
            }
        }

        return null;
    }

    /// <summary>
    /// Ids of processes showing a window with a title. Untitled ones don't count: a crashed SOLIDWORKS can
    /// linger with only a 0x0 helper window that Windows still reports as visible.
    /// </summary>
    public static HashSet<int> ProcessesWithTitledWindows()
    {
        var ids = new HashSet<int>();
        NativeMethods.EnumWindows((window, parameter) =>
        {
            if (NativeMethods.IsWindowVisible(window) && NativeMethods.GetWindowTextLength(window) > 0)
            {
                _ = NativeMethods.GetWindowThreadProcessId(window, out var processId);
                ids.Add((int)processId);
            }

            return true;
        }, IntPtr.Zero);
        return ids;
    }

    private static class NativeMethods
    {
        [DllImport("ole32.dll", CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern int CLSIDFromProgID(string progId, out Guid clsid);

        public delegate bool WindowCallback(IntPtr window, IntPtr parameter);

        [DllImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);

        [DllImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern int GetWindowTextLength(IntPtr window);

        [DllImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("ole32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern int GetRunningObjectTable(int reserved, out IRunningObjectTable table);

        [DllImport("ole32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern int CreateBindCtx(int reserved, out IBindCtx context);

        [DllImport("oleaut32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern int GetActiveObject(ref Guid clsid, IntPtr reserved, [MarshalAs(UnmanagedType.IUnknown)] out object? instance);
    }
}
