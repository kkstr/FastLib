using System.Text;
using System.Text.Json;
using FastenerStudio.Core.Bearings.Catalogue;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;

namespace FastenerStudio.App;

/// <param name="Imported">When the PDF was read; null for the copy built into the program, or none.</param>
/// <param name="Grooves">Whether it says which bearings have a snap ring groove.</param>
/// <param name="Popular">Whether it marks popular items.</param>
internal sealed record CatalogueState(
    bool Loaded, int Count, DateTime? Imported, IReadOnlyList<CatalogueChapter> Chapters, bool Grooves = false, bool Popular = false);

/// <summary>
/// The suppliers' catalogues: what was last read from the owner's own PDF, kept as bearings\skf-catalogue.csv
/// (or nsk-) next to the settings file, and failing that the copy built into the program from
/// data\skf-catalogue.csv. Those files are not in the repository, so only a build on a computer that has them
/// carries a catalogue. A supplier is "skf" or "nsk".
/// </summary>
internal sealed class CatalogueStore(UserSettingsStore settings) : IDisposable
{
    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _importing = new(1, 1);
    private readonly Dictionary<string, CatalogueIndex?> _builtIn = [];
    private readonly Dictionary<string, (DateTime Written, CatalogueIndex Index)> _cached = [];

    private string FilePath(string supplier) => Path.Combine(settings.Folder, "bearings", $"{supplier}-catalogue.csv");

    public void Dispose() => _importing.Dispose();

    public CatalogueState State(string supplier)
    {
        var (index, imported) = Current(supplier);
        return index is null
            ? new CatalogueState(false, 0, null, [])
            : new CatalogueState(true, index.Count, imported, index.Chapters(),
                index.Items.Any(i => i.Groove), index.Items.Any(i => i.Popular));
    }

    /// <summary>Null when there is no catalogue at all.</summary>
    public CatalogueIndex? Index(string supplier) => Current(supplier).Index;

    /// <summary>A damaged file is passed over (reading the PDF again mends it).</summary>
    private (CatalogueIndex? Index, DateTime? Imported) Current(string supplier)
    {
        lock (_lock)
        {
            var path = FilePath(supplier);
            try
            {
                UpdateOldFile(path);
                if (File.Exists(path))
                {
                    var written = File.GetLastWriteTimeUtc(path);
                    if (!_cached.TryGetValue(supplier, out var cached) || cached.Written != written)
                    {
                        using var file = File.OpenText(path);
                        _cached[supplier] = cached = (written, Read(file, supplier));
                    }

                    return (cached.Index, written.ToLocalTime());
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or JsonException)
            {
            }

            if (!_builtIn.TryGetValue(supplier, out var builtIn))
            {
                _builtIn[supplier] = builtIn = BuiltIn(supplier);
            }

            return (builtIn, null);
        }
    }

    private static CatalogueIndex Read(TextReader file, string supplier) =>
        new(CatalogueCsv.Read(file), supplier.ToUpperInvariant());

    /// <summary>A catalogue read by an earlier version was kept as JSON: write it as CSV, dated as it was.</summary>
    private static void UpdateOldFile(string path)
    {
        var old = Path.ChangeExtension(path, ".json");
        if (File.Exists(path) || !File.Exists(old))
        {
            return;
        }

        BearingCatalogue? catalogue;
        using (var file = File.OpenRead(old))
        {
            catalogue = JsonSerializer.Deserialize<BearingCatalogue>(file);
        }

        if (catalogue is not null)
        {
            Save(catalogue, path);
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(old));
        }
    }

    private static void Save(BearingCatalogue catalogue, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var fresh = path + ".new";
        // With a byte order mark, so a spreadsheet shows the catalogue's symbols
        using (var file = new StreamWriter(fresh, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)))
        {
            CatalogueCsv.Write(catalogue, file);
        }

        File.Move(fresh, path, overwrite: true);
    }

    private static CatalogueIndex? BuiltIn(string supplier)
    {
        using var stream = typeof(CatalogueStore).Assembly.GetManifestResourceStream($"{supplier}-catalogue.csv");
        if (stream is null)
        {
            return null;
        }

        using var file = new StreamReader(stream);
        return Read(file, supplier);
    }

    /// <summary>Reads an SKF catalogue PDF, keeping the last one if this one gives nothing. (NSK's is read with
    /// the --read-nsk command.)</summary>
    /// <returns>Why it couldn't be used, or null.</returns>
    public async Task<string?> Import(Stream pdf, CancellationToken cancel)
    {
        if (!await _importing.WaitAsync(0, cancel))
        {
            return "A catalogue is already being read.";
        }

        var upload = Path.Combine(Path.GetTempPath(), $"FastLib-{Guid.NewGuid():N}.pdf");
        try
        {
            await using (var file = File.Create(upload))
            {
                await pdf.CopyToAsync(file, cancel);
            }

            var catalogue = await Task.Run(() => ReadPdf(upload), cancel);
            if (catalogue.Count() == 0)
            {
                return "No bearing tables were found. Choose SKF's \"Rolling bearings\" catalogue PDF.";
            }

            lock (_lock)
            {
                Save(catalogue, FilePath("skf"));
            }

            return null;
        }
        // PdfPig throws many kinds of exception for a file it can't read, plain ones among them.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"The file could not be read: {ex.Message}";
        }
        finally
        {
            File.Delete(upload);
            _importing.Release();
        }
    }

    private static BearingCatalogue ReadPdf(string path)
    {
        using var document = PdfDocument.Open(path);
        return CatalogueReader.Read(document.NumberOfPages, number =>
            [.. document.GetPage(number).GetWords(NearestNeighbourWordExtractor.Instance)
                .Select(w => new PageWord(w.Text, w.BoundingBox.Left, w.BoundingBox.Bottom))]);
    }
}
