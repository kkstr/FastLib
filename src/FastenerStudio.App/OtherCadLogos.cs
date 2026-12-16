using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace FastenerStudio.App;

/// <summary>
/// The application icons of CAD systems that have no adapter yet, for the splash screen. Read from the
/// install on this computer: they are their makers' artwork, so they are never copied into the program or
/// its repository. The files are opened as data only, none of their code runs.
/// </summary>
public sealed class OtherCadLogos
{
    private const uint AsDataFile = 0x02;
    private const uint AsImageResource = 0x20;
    private const int IconResource = 3;
    private const int IconGroupResource = 14;

    private readonly ConcurrentDictionary<string, byte[]?> _logos = new();

    /// <summary>A PNG for "inventor" or "nx"; null if this computer doesn't have it.</summary>
    public byte[]? Png(string system) => system switch
    {
        "inventor" => _logos.GetOrAdd(system, _ => LargestIcon(InventorFile())),
        "nx" => _logos.GetOrAdd(system, _ => LargestIcon(NxFile())),
        _ => null,
    };

    /// <summary>The branding library of the newest Inventor.</summary>
    private static string? InventorFile() => Newest("Autodesk", "Inventor *", @"Bin\BrandRes.dll");

    /// <summary>NX (or Designcenter, its newer name): where NX says it is, else under Siemens.</summary>
    private static string? NxFile()
    {
        const string exe = @"NXBIN\ugraf.exe";
        var home = Environment.GetEnvironmentVariable("UGII_BASE_DIR");
        return !string.IsNullOrWhiteSpace(home) && File.Exists(Path.Combine(home, exe))
            ? Path.Combine(home, exe)
            : Newest("Siemens", "*", exe);
    }

    private static string? Newest(string maker, string folders, string file)
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), maker);
        return Directory.Exists(root)
            ? Directory.EnumerateDirectories(root, folders)
                .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase)
                .Select(f => Path.Combine(f, file))
                .FirstOrDefault(File.Exists)
            : null;
    }

    /// <summary>The largest picture of a file's first icon, when it is stored as a PNG (256 px ones are).</summary>
    private static byte[]? LargestIcon(string? path)
    {
        if (path is null)
        {
            return null;
        }

        var module = LoadLibraryEx(path, IntPtr.Zero, AsDataFile | AsImageResource);
        if (module == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var first = IntPtr.Zero;
            var isNamed = false;
            var name = "";
            EnumResourceNames(module, IconGroupResource, (_, _, found, _) =>
            {
                // Numbers are passed in the pointer itself; names are only valid during the call.
                isNamed = (ulong)found > ushort.MaxValue;
                name = isNamed ? Marshal.PtrToStringUni(found)! : "";
                first = found;
                return false;
            }, IntPtr.Zero);

            var group = isNamed ? Read(module, FindResource(module, name, IconGroupResource))
                : Read(module, FindResource(module, first, IconGroupResource));
            if (group is null || group.Length < 6)
            {
                return null;
            }

            // GRPICONDIR: a 6 byte header, then 14 bytes per picture (width 0 means 256).
            var best = Enumerable.Range(0, BitConverter.ToUInt16(group, 4))
                .Select(i => 6 + (14 * i))
                .Where(at => at + 14 <= group.Length)
                .Select(at => (Width: group[at] == 0 ? 256 : group[at], Bits: BitConverter.ToUInt16(group, at + 6),
                    Id: BitConverter.ToUInt16(group, at + 12)))
                .OrderByDescending(p => p.Width).ThenByDescending(p => p.Bits)
                .FirstOrDefault();
            var picture = Read(module, FindResource(module, best.Id, IconResource));
            return picture is [0x89, (byte)'P', (byte)'N', (byte)'G', ..] ? picture : null;
        }
        finally
        {
            FreeLibrary(module);
        }
    }

    private static byte[]? Read(IntPtr module, IntPtr resource)
    {
        if (resource == IntPtr.Zero)
        {
            return null;
        }

        var data = LockResource(LoadResource(module, resource));
        if (data == IntPtr.Zero)
        {
            return null;
        }

        var bytes = new byte[SizeofResource(module, resource)];
        Marshal.Copy(data, bytes, 0, bytes.Length);
        return bytes;
    }

    private delegate bool NameCallback(IntPtr module, IntPtr type, IntPtr name, IntPtr parameter);

    [DllImport("kernel32", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr LoadLibraryEx(string fileName, IntPtr file, uint flags);

    [DllImport("kernel32", ExactSpelling = true)]
    private static extern bool FreeLibrary(IntPtr module);

    [DllImport("kernel32", EntryPoint = "EnumResourceNamesW", ExactSpelling = true)]
    private static extern bool EnumResourceNames(IntPtr module, IntPtr type, NameCallback callback, IntPtr parameter);

    [DllImport("kernel32", EntryPoint = "FindResourceW", ExactSpelling = true)]
    private static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);

    [DllImport("kernel32", EntryPoint = "FindResourceW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr FindResource(IntPtr module, string name, IntPtr type);

    [DllImport("kernel32", ExactSpelling = true)]
    private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);

    [DllImport("kernel32", ExactSpelling = true)]
    private static extern IntPtr LockResource(IntPtr resourceData);

    [DllImport("kernel32", ExactSpelling = true)]
    private static extern int SizeofResource(IntPtr module, IntPtr resource);
}
