using System.Text;

namespace FastenerStudio.App;

/// <summary>Writes a file so that being cut off halfway leaves the one that was there.</summary>
internal static class SafeFile
{
    public static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var next = path + ".new";
        using (var file = new FileStream(next, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            file.Write(new UTF8Encoding(false).GetBytes(text));
            file.Flush(flushToDisk: true); // or a power cut could leave the new name with nothing in it
        }

        File.Move(next, path, overwrite: true);
    }
}
