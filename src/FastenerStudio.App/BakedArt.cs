using System.Text;
using FastenerStudio.Cad.Inventor;
using FastenerStudio.Cad.SolidWorks;
using FastenerStudio.Core.Cad;

namespace FastenerStudio.App;

/// <summary>
/// The CAD systems' logos, icons and menu colours, saved from this computer's installs into data\art and built
/// into the program, for a PC that has none of them. They are their makers' artwork: data\ is not in the
/// repository, and a public build leaves them out. Where a build carries none, the installs are read as before.
/// </summary>
internal static class BakedArt
{
    private const string Prefix = "vendor-art/";
    private static readonly string[] Systems = ["solidworks", "inventor", "nx"];

    /// <summary>A file by its path under data\art, e.g. "logos/nx.png"; null if this build doesn't carry it.</summary>
    public static byte[]? Read(string path)
    {
        // The build names a file in a folder with Windows' separator
        using var stream = typeof(BakedArt).Assembly.GetManifestResourceStream(Prefix + path.Replace('/', '\\'));
        if (stream is null)
        {
            return null;
        }

        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    public static string? Text(string path) => Read(path) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;

    /// <summary>The "--save-art" command: writes what the installs here have, for the next build to carry.</summary>
    public static void Save(string folder)
    {
        var solidWorks = new SolidWorksIcons();
        var inventor = new InventorIcons();
        var nx = new NxIcons();
        var logos = new CadLogos();
        var themes = new CadThemes(solidWorks);
        var saved = 0;

        void Write(string path, byte[]? bytes)
        {
            if (bytes is null)
            {
                return;
            }

            var file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, bytes);
            saved++;
        }

        foreach (var name in InventorIcons.Known.Union(NxIcons.Known, StringComparer.Ordinal))
        {
            Write($"icons/solidworks/{name}.png", solidWorks.Png(name));
            Write($"icons/inventor/{name}.ico", inventor.Icon(name));
            Write($"icons/nx/{name}.png", nx.Png(name));
        }

        foreach (var system in Systems)
        {
            Write($"logos/{system}.png", logos.Png(system));
            Write($"themes/{system}.css", themes.Css(system) is { } css ? Encoding.UTF8.GetBytes("/* Saved from an install */\n" + css) : null);
        }

        // The logo on the drawing sheet, as each adapter gives it
        Write("sheet/solidworks.png", solidWorks.Logo() ?? logos.Png("solidworks"));
        ICadAdapter other = new InventorAdapter();
        Write("sheet/inventor.png", other.Logo() ?? logos.Png("inventor"));

        Console.WriteLine($"Saved {saved} files to {Path.GetFullPath(folder)}");
    }
}
