using System.Runtime.InteropServices;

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

    private static class NativeMethods
    {
        [DllImport("ole32.dll", CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern int CLSIDFromProgID(string progId, out Guid clsid);

        [DllImport("oleaut32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static extern int GetActiveObject(ref Guid clsid, IntPtr reserved, [MarshalAs(UnmanagedType.IUnknown)] out object? instance);
    }
}
