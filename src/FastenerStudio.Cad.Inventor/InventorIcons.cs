using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Resources;
using System.Text.RegularExpressions;

namespace FastenerStudio.Cad.Inventor;

/// <summary>
/// Inventor's own ribbon icons, read from the install on this computer while the program runs. They are
/// Autodesk's artwork, so they are never copied into the program or its repository. The image assemblies are
/// opened as data only: none of their code runs, and Inventor needn't be running. Icons are asked for by the
/// SOLIDWORKS name the page uses, and translated here.
/// </summary>
public sealed partial class InventorIcons
{
    // The white and grey set of the current Inventor look, then the coloured set for what it lacks.
    private static readonly (string Library, string Folder)[] Sets =
    [
        ("InvAIRLookImages.dll", "resources/light/icons/ribbon/"),
        ("InvAIRLookColorImages.dll", "resources/coloricons/"),
    ];

    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        ["ANNOTATIONS_COSMETIC_THREAD"] = "inv_model_thread_cmd",
        ["ANNOTATIONS_DOWEL_PIN"] = "design_pinjoint",
        ["ASSEMBLIES_FASTENER_STACK"] = "inv_da_boltedconnection_cmd",
        ["ASSEMBLY_MATE_CONCENTRIC"] = "inv_2dsketch_concentricconstraint_cmd",
        ["ASSEMBLY_MATE_SCREW"] = "design_powerscrew",
        ["AU_SHS"] = "framegen_insertprofile",
        ["CONFIGURATION_TABLE"] = "inv_tools_createipart_cmd",
        ["CW_BEARING_CONNECTION"] = "design_bearing",
        ["CW_MATERIAL_SELECTED_ITEMS"] = "inv_model_materials_cmd",
        ["DIMENSIONS_HORIZ"] = "inv_sketch_dimension_cmd_wrapper",
        ["DRAWING_BATCH"] = "cc_publish_batch",
        ["FEATURES_CIRCULAR_PATTERN"] = "inv_model_circularpattern_cmd",
        ["FEATURES_EXTRUDE_BOSS"] = "inv_model_extrude_cmd",
        ["FEATURES_HOLE_WIZARD"] = "inv_model_hole_cmd",
        ["FEATURES_REVOLVED_BOSS_BASE"] = "inv_model_revolve_cmd",
        ["FEATURES_THREAD_WIZARD"] = "inv_model_thread_cmd",
        ["FEAT_CYLINDRICAL_FACE"] = "inv_model_cylinder_cmd",
        ["FEAT_DEPTHD"] = "inv_tools_measuredistance_cmd",
        ["NUMERICAL_PARAMETERS"] = "inv_tools_parameters_cmd",
        ["STANDARD_COPY"] = "inv_edit_copy_cmd",
        ["STANDARD_HELP"] = "inv_help_menuhelptopics_cmd",
        ["STANDARD_OPEN"] = "inv_file_open_cmd",
        ["STANDARD_OPTIONS"] = "inv_tools_applicationoptions",
        ["STANDARD_PRINT"] = "inv_file_print_cmd",
        ["STANDARD_REBUILD"] = "inv_quickaccess_localupdate_cmd",
        ["FLYOUT_MACROS"] = "inv_quickaccess_localupdate_cmd",
        ["STANDARD_SAVE"] = "inv_file_save_cmd",
        ["STANDARD_UNDO"] = "inv_edit_undo_cmd",
        ["TBSTC_BOLT_COMPONENT"] = "inv_da_boltedconnection_cmd",
        ["TBSTC_NUT_COMPONENT"] = "inv_model_hole_cmd",
        ["TBSTC_WASHER_COMPONENT"] = "inv_2dsketch_concentricconstraint_cmd",
        ["TOOLS_CHECK"] = "inv_check",
        ["WELDMENT_STRUCT_MEMBER"] = "framegen_insertprofile",
    };

    /// <summary>Every icon name the page uses.</summary>
    public static IEnumerable<string> Known => Names.Keys;

    private readonly Lock _lock = new();
    private readonly Lazy<IReadOnlyList<(ResourceReader Reader, string Folder, HashSet<string> Keys)>> _sets = new(Open);

    /// <summary>An .ico file for the SOLIDWORKS icon name; null if this computer doesn't have it.</summary>
    public byte[]? Icon(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!ValidName().IsMatch(name) || !Names.TryGetValue(name, out var found))
        {
            return null;
        }

        lock (_lock)
        {
            foreach (var (reader, folder, keys) in _sets.Value)
            {
                foreach (var size in (string[])["_32x32.ico", "_16x16.ico"])
                {
                    var key = folder + found + size;
                    if (!keys.Contains(key))
                    {
                        continue;
                    }

                    reader.GetResourceData(key, out _, out var data);
                    return data.Length > 4 ? data[4..] : null; // a stream resource: its length, then its bytes
                }
            }
        }

        return null;
    }

    private static List<(ResourceReader, string, HashSet<string>)> Open()
    {
        var sets = new List<(ResourceReader, string, HashSet<string>)>();
        if (InstallFolder() is not { } bin)
        {
            return sets;
        }

        foreach (var (library, folder) in Sets)
        {
            try
            {
                if (Resources(Path.Combine(bin, library)) is not { } bytes)
                {
                    continue;
                }

                var reader = new ResourceReader(new MemoryStream(bytes, writable: false));
                var keys = new HashSet<string>(StringComparer.Ordinal);
                var each = reader.GetEnumerator();
                while (each.MoveNext())
                {
                    keys.Add((string)each.Key);
                }

                sets.Add((reader, folder, keys));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException or ArgumentException)
            {
                // No icons from this one: the page shows a plain square.
            }
        }

        return sets;
    }

    /// <summary>The ".resources" blob embedded in a .NET assembly, read without loading the assembly.</summary>
    private static byte[]? Resources(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        using var pe = new PEReader(File.OpenRead(path));
        var metadata = pe.GetMetadataReader();
        var start = pe.PEHeaders.CorHeader!.ResourcesDirectory.RelativeVirtualAddress;
        foreach (var handle in metadata.ManifestResources)
        {
            var resource = metadata.GetManifestResource(handle);
            if (!resource.Implementation.IsNil
                || !metadata.GetString(resource.Name).EndsWith(".resources", StringComparison.Ordinal))
            {
                continue;
            }

            var block = pe.GetSectionData(start + (int)resource.Offset).GetReader();
            return block.ReadBytes(block.ReadInt32());
        }

        return null;
    }

    /// <summary>The Bin folder of the newest installed Inventor.</summary>
    private static string? InstallFolder()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Autodesk");
        return Directory.Exists(root)
            ? Directory.EnumerateDirectories(root, "Inventor *")
                .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase)
                .Select(f => Path.Combine(f, "Bin"))
                .FirstOrDefault(f => File.Exists(Path.Combine(f, Sets[0].Library)))
            : null;
    }

    [GeneratedRegex("^[A-Z0-9_]{1,80}$")]
    private static partial Regex ValidName();
}
