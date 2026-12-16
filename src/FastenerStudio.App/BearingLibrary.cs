using FastenerStudio.Core.Bearings;

namespace FastenerStudio.App;

/// <summary>What is in the owner's catalogue file for one supplier.</summary>
/// <param name="Exists">False until the blank file has been made.</param>
/// <param name="Listed">Designations with figures filled in.</param>
/// <param name="Problems">Rows that couldn't be used, or why the file couldn't be read.</param>
public sealed record BearingDataState(string Path, bool Exists, int Listed, IReadOnlyList<string> Problems);

/// <summary>
/// The owner's supplier figures: bearings\SKF.csv and bearings\NSK.csv next to the settings file, so
/// nothing from a catalogue is ever in the program or its repository. Read afresh each time, so an edit
/// shows at once.
/// </summary>
public sealed class BearingLibrary(UserSettingsStore settings)
{
    public string PathFor(BearingSupplier supplier) =>
        Path.Combine(settings.Folder, "bearings", supplier.Name + ".csv");

    public SupplierCatalogue Load(string? supplierId) =>
        BearingSupplier.Find(supplierId) is { } supplier ? Read(PathFor(supplier)) : SupplierCatalogue.Empty;

    public BearingDataState State(BearingSupplier supplier)
    {
        var path = PathFor(supplier);
        var catalogue = Read(path);
        return new BearingDataState(path, File.Exists(path), catalogue.Count, [.. catalogue.Problems.Take(10)]);
    }

    /// <summary>Writes the blank file to fill in. An existing file is never overwritten.</summary>
    public BearingDataState CreateTemplate(BearingSupplier supplier)
    {
        var path = PathFor(supplier);
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(file);
            writer.Write(SupplierCatalogue.Template(supplier));
        }

        return State(supplier);
    }

    private static SupplierCatalogue Read(string path)
    {
        if (!File.Exists(path))
        {
            return SupplierCatalogue.Empty;
        }

        try
        {
            // Excel holds the file open while it is being edited.
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(file);
            return SupplierCatalogue.Parse(reader.ReadToEnd());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return SupplierCatalogue.Unreadable($"The file could not be read: {ex.Message}");
        }
    }
}
