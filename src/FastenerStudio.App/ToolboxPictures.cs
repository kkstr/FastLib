using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace FastenerStudio.App;

/// <summary>
/// SOLIDWORKS Toolbox's own pictures of each kind of part: the thumbnails Windows makes of the Toolbox part
/// files, read from the Toolbox on this computer. They are Dassault's artwork, so they are never copied into
/// the program or its repository, and SOLIDWORKS is not started. The white behind them is cleared and they are
/// lightened, as many are black oxide and the ribbon is dark.
/// </summary>
public sealed class ToolboxPictures
{
    private const int Size = 64;
    private const double Lighten = 0.6; // a gamma: under 1 lifts the dark parts
    private const double HeadEnd = 0.72; // of a long screw's picture: what tells the types apart is its head
    private const int ThumbnailOnly = 0x8;

    // The page's id for a kind of part, and its Toolbox part under the "browser" folder. Toolbox has no button
    // head with a collar and no lip seal.
    private static readonly Dictionary<string, string> Parts = new(StringComparer.Ordinal)
    {
        ["iso4017"] = @"ISO\bolts and screws\hex bolts and screws\hex screw gradeab_iso",
        ["iso4014"] = @"ISO\bolts and screws\hex bolts and screws\hex bolt gradeab_iso",
        ["iso4018"] = @"ISO\bolts and screws\hex bolts and screws\hex screw gradec_iso",
        ["iso4016"] = @"ISO\bolts and screws\hex bolts and screws\hex bolt gradec_iso",
        ["iso4162"] = @"ISO\bolts and screws\hex bolts and screws\hex flange bolt small_iso",
        ["iso4762"] = @"ISO\bolts and screws\hexagon socket head screws\socket head cap screw_iso",
        ["iso10642"] = @"ISO\bolts and screws\hexagon socket head screws\socket countersunk head screw_iso",
        ["iso7380-1"] = @"ISO\bolts and screws\hexagon socket head screws\socket button head screw_iso",
        ["iso4026"] = @"ISO\bolts and screws\set screws - socket\socket set screw flat point_iso",
        ["iso4027"] = @"ISO\bolts and screws\set screws - socket\socket set screw cone point_iso",
        ["iso4028"] = @"ISO\bolts and screws\set screws - socket\socket set screw dog point_iso",
        ["iso4029"] = @"ISO\bolts and screws\set screws - socket\socket set screw cup point_iso",
        ["iso4032"] = @"ISO\nuts\hex nuts\hex nut style 1 gradeab_iso",
        ["iso4035"] = @"ISO\nuts\hex nuts\hex thin nut chamfered gradeab_iso",
        ["iso4033"] = @"ISO\nuts\hex nuts\hex nut style 2 gradeab_iso",
        ["iso4034"] = @"ISO\nuts\hex nuts\hex nut gradec_iso",
        ["iso4161"] = @"ISO\nuts\hex nuts\hex flange nut gradea_iso",
        ["iso7040"] = @"ISO\nuts\hex nuts - prevailing torque\torque nut 01_iso",
        ["iso7089"] = @"ISO\washers\plain washers\plain washer normal grade a_iso",
        ["iso7090"] = @"ISO\washers\plain washers\plain washer chamfered grade a_iso",
        ["iso7092"] = @"ISO\washers\plain washers\plain washer small grade a_iso",
        ["iso7093"] = @"ISO\washers\plain washers\plain washer large grade ac_iso",
        ["iso7094"] = @"ISO\washers\plain washers\plain washer xlarge grade c_iso",
        ["iso2338"] = @"ISO\pins\parallel\parallel pin unhardened_iso",
        ["iso8734"] = @"ISO\pins\parallel\parallel pin hardened_iso",
        ["din471"] = @"DIN\retaining rings\external\circlip for shafts normal_din",
        ["din472"] = @"DIN\retaining rings\internal\circlip for bores normal_din",
        ["iso3601"] = @"ISO\o-rings\all o-rings\o-rings series a_iso",
        ["deep-groove"] = @"ISO\bearings\ball bearings\radial ball bearing_68_iso",
        ["angular-contact"] = @"ISO\bearings\ball bearings\angular contact ball bearing_68_iso",
        ["cylindrical-nu"] = @"ISO\bearings\roller bearings\radial cylindrical roller bearing_iso",
        ["thrust"] = @"ISO\bearings\ball bearings\thrust ball bearing_68_iso",
    };

    // Drawn lying from the head at the bottom left to the tip at the top right
    private static readonly HashSet<string> Screws = new(StringComparer.Ordinal)
    {
        "iso4017", "iso4014", "iso4018", "iso4016", "iso4162", "iso4762", "iso10642", "iso7380-1",
    };

    private readonly ConcurrentDictionary<string, Lazy<byte[]?>> _pictures = new(StringComparer.Ordinal);
    private readonly Lock _oneAtATime = new();

    /// <summary>A PNG for the page's id of a kind of part; null when this computer has no picture of it.</summary>
    public byte[]? Png(string id) =>
        Parts.TryGetValue(id, out var part)
            ? _pictures.GetOrAdd(id, _ => new Lazy<byte[]?>(() => Read(part, Screws.Contains(id)))).Value
            : null;

    private byte[]? Read(string part, bool headEnd)
    {
        if (SolidWorksRegistry.Newest("General", "Toolbox Data Location") is not { } toolbox)
        {
            return null;
        }

        var file = Path.Combine(toolbox, "browser", part + ".sldprt");
        if (!File.Exists(file))
        {
            return null;
        }

        lock (_oneAtATime)
        {
            // The shell's thumbnail makers expect a single threaded apartment; request threads are not.
            byte[]? png = null;
            var thread = new Thread(() => png = Thumbnail(file, headEnd));
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            return png;
        }
    }

    private static byte[]? Thumbnail(string file, bool headEnd)
    {
        var bitmap = IntPtr.Zero;
        var screen = IntPtr.Zero;
        try
        {
            var id = typeof(IShellItemImageFactory).GUID;
            SHCreateItemFromParsingName(file, IntPtr.Zero, ref id, out var item);
            if (item.GetImage(new NativeSize(256, 256), ThumbnailOnly, out bitmap) != 0)
            {
                return null;
            }

            screen = CreateCompatibleDC(IntPtr.Zero);
            var info = new BitmapInfo { Size = 40 };
            if (GetDIBits(screen, bitmap, 0, 0, null, ref info, 0) == 0 || info.Width is < 1 or > 1024 || Math.Abs(info.Height) is < 1 or > 1024)
            {
                return null;
            }

            var (width, height) = (info.Width, Math.Abs(info.Height));
            info.Height = -height; // the top row first
            info.Planes = 1;
            info.BitCount = 32;
            info.Compression = 0;
            var pixels = new byte[width * height * 4];
            return GetDIBits(screen, bitmap, 0, (uint)height, pixels, ref info, 0) == height ? Icon(pixels, width, height, headEnd) : null;
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            if (screen != IntPtr.Zero)
            {
                DeleteDC(screen);
            }

            if (bitmap != IntPtr.Zero)
            {
                DeleteObject(bitmap);
            }
        }
    }

    /// <summary>The part alone, square and small: from blue, green, red pixels on white to a PNG. With
    /// <paramref name="headEnd"/>, only the bottom left of it, where a screw's head is.</summary>
    private static byte[]? Icon(byte[] bgra, int width, int height, bool headEnd)
    {
        bool White(int x, int y)
        {
            var at = ((y * width) + x) * 4;
            return bgra[at] >= 250 && bgra[at + 1] >= 250 && bgra[at + 2] >= 250;
        }

        var (left, top, right, bottom) = (width, height, -1, -1);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (!White(x, y))
                {
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
                }
            }
        }

        if (right < 0)
        {
            return null;
        }

        var side = Math.Max(right - left, bottom - top) + 1;
        var originX = left - ((side - (right - left + 1)) / 2);
        var originY = top - ((side - (bottom - top + 1)) / 2);
        if (headEnd)
        {
            side = (int)(side * HeadEnd);
            (originX, originY) = (left, bottom + 1 - side);
        }

        var lift = Enumerable.Range(0, 256).Select(v => 255 * Math.Pow(v / 255.0, Lighten)).ToArray();
        var rgba = new byte[Size * Size * 4];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                // The average of the pixels this one covers; cleared ones count as nothing.
                var x0 = originX + (x * side / Size);
                var x1 = Math.Max(originX + ((x + 1) * side / Size), x0 + 1);
                var y0 = originY + (y * side / Size);
                var y1 = Math.Max(originY + ((y + 1) * side / Size), y0 + 1);
                double red = 0, green = 0, blue = 0;
                var solid = 0;
                for (var sy = y0; sy < y1; sy++)
                {
                    for (var sx = x0; sx < x1; sx++)
                    {
                        if (sx < 0 || sy < 0 || sx >= width || sy >= height || White(sx, sy))
                        {
                            continue;
                        }

                        var from = ((sy * width) + sx) * 4;
                        (red, green, blue, solid) = (red + lift[bgra[from + 2]], green + lift[bgra[from + 1]], blue + lift[bgra[from]], solid + 1);
                    }
                }

                if (solid > 0)
                {
                    var at = ((y * Size) + x) * 4;
                    (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) =
                        ((byte)(red / solid), (byte)(green / solid), (byte)(blue / solid), (byte)(255 * solid / ((x1 - x0) * (y1 - y0))));
                }
            }
        }

        return PngFile.Encode(Size, Size, rgba);
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativeSize(int Width, int Height);

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int ImageSize;
        public int XPixelsPerMeter;
        public int YPixelsPerMeter;
        public int ColorsUsed;
        public int ColorsImportant;

        // Room for the three colour masks GetDIBits may write after the header.
        public int RedMask;
        public int GreenMask;
        public int BlueMask;
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(NativeSize size, int flags, out IntPtr bitmap);
    }

    [DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid id,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

    [DllImport("gdi32", ExactSpelling = true)]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32", ExactSpelling = true)]
    private static extern bool DeleteDC(IntPtr dc);

    [DllImport("gdi32", ExactSpelling = true)]
    private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, [Out] byte[]? bits, ref BitmapInfo info, uint usage);

    [DllImport("gdi32", ExactSpelling = true)]
    private static extern bool DeleteObject(IntPtr handle);
}
