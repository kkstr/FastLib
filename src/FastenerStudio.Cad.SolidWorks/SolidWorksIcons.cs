using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace FastenerStudio.Cad.SolidWorks;

/// <summary>
/// SOLIDWORKS's own toolbar icons, read from the install on this computer while the program runs. They are
/// Dassault Systèmes' artwork, so they are never copied into the program or its repository. The DLLs are
/// opened as data only: none of their code runs, and SOLIDWORKS needn't be running.
/// </summary>
public sealed partial class SolidWorksIcons
{
    private const uint AsDataFile = 0x02;
    private const uint AsImageResource = 0x20;
    private static readonly string[] Libraries = ["swStyleBlueu.dll", "swStyleColoru.dll"];
    private static readonly string[] Sizes = ["_40", "_32", ""];

    private readonly Lazy<IReadOnlyList<IntPtr>> _modules = new(Open);
    private readonly ConcurrentDictionary<string, byte[]?> _icons = new();

    /// <summary>A PNG by its SOLIDWORKS name without the "PNG_" prefix, e.g. "STANDARD_SAVE"; null if this
    /// computer doesn't have it.</summary>
    /// <summary>The red "3DS SOLIDWORKS" wordmark at its largest, for the drawing sheet.</summary>
    public byte[]? Logo() => Png("LOGO_CAPTION_RED_128") ?? Png("LOGO_CAPTION_RED");

    public byte[]? Png(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return ValidName().IsMatch(name) ? _icons.GetOrAdd(name, Read) : null;
    }

    private byte[]? Read(string name)
    {
        foreach (var size in Sizes)
        {
            foreach (var module in _modules.Value)
            {
                var resource = FindResource(module, $"PNG_{name}{size}", "PNG");
                if (resource == IntPtr.Zero)
                {
                    continue;
                }

                var data = LockResource(LoadResource(module, resource));
                if (data != IntPtr.Zero)
                {
                    var bytes = new byte[SizeofResource(module, resource)];
                    Marshal.Copy(data, bytes, 0, bytes.Length);
                    return bytes;
                }
            }
        }

        return null;
    }

    private static List<IntPtr> Open()
    {
        var folder = InstallFolder();
        return [.. Libraries
            .Select(name => Path.Combine(folder, name))
            .Where(File.Exists)
            .Select(path => LoadLibraryEx(path, IntPtr.Zero, AsDataFile | AsImageResource))
            .Where(module => module != IntPtr.Zero)];
    }

    /// <summary>The newest installed release, from the registry.</summary>
    private static string InstallFolder()
    {
        using var root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\SolidWorks");
        var releases = root?.GetSubKeyNames()
            .Where(n => n.StartsWith("SOLIDWORKS 2", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(n => n, StringComparer.Ordinal) ?? Enumerable.Empty<string>();
        foreach (var release in releases)
        {
            using var setup = root!.OpenSubKey(release + @"\Setup");
            if (setup?.GetValue("SolidWorks Folder") is string folder && Directory.Exists(folder))
            {
                return folder;
            }
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "SOLIDWORKS Corp", "SOLIDWORKS");
    }

    [GeneratedRegex("^[A-Z0-9_]{1,80}$")]
    private static partial Regex ValidName();

    [DllImport("kernel32", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr LoadLibraryEx(string fileName, IntPtr file, uint flags);

    [DllImport("kernel32", EntryPoint = "FindResourceW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr FindResource(IntPtr module, string name, string type);

    [DllImport("kernel32", ExactSpelling = true)]
    private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);

    [DllImport("kernel32", ExactSpelling = true)]
    private static extern IntPtr LockResource(IntPtr resourceData);

    [DllImport("kernel32", ExactSpelling = true)]
    private static extern int SizeofResource(IntPtr module, IntPtr resource);
}
