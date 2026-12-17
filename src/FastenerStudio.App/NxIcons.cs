using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Compression;

namespace FastenerStudio.App;

/// <summary>
/// NX's own icons for the page's NX look, read out of the archives in the NX install on this computer
/// (UGII\bitmaps\*.bma). They are Siemens' artwork: never copied into the program or its repository. There
/// is no NX adapter; this is only pictures. The page asks by SOLIDWORKS names, as it does for Inventor.
/// </summary>
public sealed class NxIcons
{
    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        ["ANNOTATIONS_COSMETIC_THREAD"] = "thread",
        ["ANNOTATIONS_DOWEL_PIN"] = "cylinder",
        ["ASSEMBLIES_FASTENER_STACK"] = "fastener_assembly",
        ["ASSEMBLY_MATE_CONCENTRIC"] = "constraint_concentric",
        ["ASSEMBLY_MATE_SCREW"] = "machine_screw",
        ["AU_SHS"] = "frame3d_square_tube",
        ["CONFIGURATION_TABLE"] = "spreadsheet",
        ["CW_BEARING_CONNECTION"] = "deep_groove_ball_bearing",
        ["CW_MATERIAL_SELECTED_ITEMS"] = "assign_material",
        ["DIMENSIONS_HORIZ"] = "drafting_dimension",
        ["DRAWING_BATCH"] = "process_batch",
        ["FEATURES_CIRCULAR_PATTERN"] = "pattern_feature",
        ["FEATURES_EXTRUDE_BOSS"] = "extrude",
        ["FEATURES_HOLE_WIZARD"] = "hole",
        ["FEATURES_REVOLVED_BOSS_BASE"] = "revolve_outline",
        ["FEATURES_THREAD_WIZARD"] = "thread",
        ["FEAT_CYLINDRICAL_FACE"] = "select_face_cylinder",
        ["FEAT_DEPTHD"] = "free_measurement_method",
        ["I3DVIEW_ZOOM_FIT"] = "fit",
        ["NUMERICAL_PARAMETERS"] = "expressions",
        ["STANDARD_OPEN"] = "open",
        ["STANDARD_PRINT"] = "print",
        ["STANDARD_REBUILD"] = "model_update_plus",
        ["STANDARD_SAVE"] = "save",
        ["STANDARD_UNDO"] = "undo",
        ["TBSTC_BOLT_COMPONENT"] = "machine_screw",
        ["TBSTC_NUT_COMPONENT"] = "nut",
        ["TBSTC_WASHER_COMPONENT"] = "concentric_arcs",
        ["TOOLS_CHECK"] = "checkblue",
        ["WELDMENT_STRUCT_MEMBER"] = "frame3d_square_tube",
        ["NX_DOCUMENT"] = "model", // only NX's look asks: its document tab
    };

    // The dark theme's own picture when it has one, else the general one (both 48 px).
    private readonly Lazy<Archive?> _dark = new(() => Archive.Open("darkstyle_high_quality.2l.bma"));
    private readonly Lazy<Archive?> _general = new(() => Archive.Open("high_quality.2l.bma"));
    private readonly ConcurrentDictionary<string, byte[]?> _cache = new(StringComparer.Ordinal);
    private readonly Lazy<byte[]?> _logo = new(() => Archive.Open("high_quality.8s.bma")?.Png("nx_app.8s.bmp"));

    /// <summary>NX's application icon from before it became Designcenter (128 px), which the NX look puts on
    /// the drawing; null if NX isn't installed.</summary>
    public byte[]? ClassicLogo => _logo.Value;

    /// <summary>A PNG for a SOLIDWORKS icon name; null if there is none or NX isn't installed.</summary>
    public byte[]? Png(string name) =>
        Names.TryGetValue(name, out var nx)
            ? _cache.GetOrAdd(nx, n => _dark.Value?.Png($"[darkstyle].{n}.2l.bmp") ?? _general.Value?.Png($"{n}.2l.bmp"))
            : null;

    /// <summary>
    /// A .bma archive, big-endian: magic, version, count, then per picture the offsets of its name and data and
    /// its unpacked size. Names and data are each stored back to back; each picture is a zlib-packed BMP.
    /// </summary>
    private sealed class Archive
    {
        private const uint Magic = 0x12343210;
        private const int Header = 12;
        private const int Entry = 12;

        private readonly string _path;
        private readonly Dictionary<string, (long Offset, int Packed, int Size)> _pictures;

        private Archive(string path, Dictionary<string, (long, int, int)> pictures) => (_path, _pictures) = (path, pictures);

        public static Archive? Open(string file)
        {
            if (OtherCadLogos.NxFolder() is not { } home)
            {
                return null;
            }

            var path = Path.Combine(home, "UGII", "bitmaps", file);
            try
            {
                var bytes = File.ReadAllBytes(path);
                if (bytes.Length < Header || Read(bytes, 0) != Magic)
                {
                    return null;
                }

                var count = checked((int)Read(bytes, 8));
                if (count < 1 || count > (bytes.Length - Header) / Entry)
                {
                    return null;
                }

                var entries = Enumerable.Range(0, count)
                    .Select(i => Header + (Entry * i))
                    .Select(at => (Name: (int)Read(bytes, at), Data: (int)Read(bytes, at + 4), Size: (int)Read(bytes, at + 8)))
                    .ToArray();
                var pictures = new Dictionary<string, (long, int, int)>(count, StringComparer.Ordinal);
                for (var i = 0; i < count; i++)
                {
                    var nameEnd = i + 1 < count ? entries[i + 1].Name : entries[0].Data;
                    var dataEnd = i + 1 < count ? entries[i + 1].Data : bytes.Length;
                    var (name, data, size) = entries[i];
                    if (name < 0 || nameEnd < name || nameEnd > bytes.Length || data < 0 || dataEnd < data || dataEnd > bytes.Length)
                    {
                        return null;
                    }

                    var text = System.Text.Encoding.Latin1.GetString(bytes, name, nameEnd - name).TrimEnd('\0');
                    pictures[text] = (data, dataEnd - data, size);
                }

                return new Archive(path, pictures);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OverflowException)
            {
                return null;
            }
        }

        public byte[]? Png(string name)
        {
            // An icon is a few kilobytes: anything far bigger is not one.
            if (!_pictures.TryGetValue(name, out var picture) || picture.Size is < 54 or > 1 << 20)
            {
                return null;
            }

            try
            {
                var packed = new byte[picture.Packed];
                using (var file = File.OpenRead(_path))
                {
                    file.Position = picture.Offset;
                    file.ReadExactly(packed);
                }

                var bmp = new byte[picture.Size];
                using (var unpack = new ZLibStream(new MemoryStream(packed), CompressionMode.Decompress))
                {
                    unpack.ReadExactly(bmp);
                }

                return PngOfBmp(bmp);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                return null;
            }
        }

        private static uint Read(byte[] bytes, int at) => BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at, 4));
    }

    /// <summary>A PNG of a 32 bit BMP with transparency, which is what NX's icons are. Null for any other.</summary>
    private static byte[]? PngOfBmp(byte[] bmp)
    {
        if (bmp.Length < 54 || bmp[0] != 'B' || bmp[1] != 'M' || BinaryPrimitives.ReadUInt16LittleEndian(bmp.AsSpan(28)) != 32)
        {
            return null;
        }

        var start = BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(10));
        var width = BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(18));
        var height = BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(22)); // positive: the bottom row is first
        var rows = Math.Abs((long)height);
        if (width is < 1 or > 512 || rows is < 1 or > 512 || start < 54 || start + (rows * width * 4) > bmp.Length)
        {
            return null;
        }

        // Each PNG row is a filter byte (0 = none) and then red, green, blue, alpha; the BMP has blue first.
        var line = 1 + (width * 4);
        var pixels = new byte[line * (int)rows];
        for (var y = 0; y < rows; y++)
        {
            var from = start + ((height > 0 ? (int)rows - 1 - y : y) * width * 4);
            for (var x = 0; x < width; x++)
            {
                var at = (y * line) + 1 + (x * 4);
                var source = from + (x * 4);
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) =
                    (bmp[source + 2], bmp[source + 1], bmp[source], bmp[source + 3]);
            }
        }

        using var packed = new MemoryStream();
        using (var pack = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            pack.Write(pixels);
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), (int)rows);
        header[8] = 8; // bits per channel
        header[9] = 6; // red, green, blue and alpha

        using var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(png, "IHDR"u8, header);
        WriteChunk(png, "IDAT"u8, packed.ToArray());
        WriteChunk(png, "IEND"u8, []);
        return png.ToArray();
    }

    private static void WriteChunk(MemoryStream png, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        png.Write(number);
        png.Write(type);
        png.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~Crc(Crc(uint.MaxValue, type), data));
        png.Write(number);
    }

    private static uint Crc(uint crc, ReadOnlySpan<byte> bytes)
    {
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc >> 1) ^ (0xEDB88320u & (0u - (crc & 1)));
            }
        }

        return crc;
    }
}
