using System.Text;
using System.Text.Json;
using FastenerStudio.Core.Bearings.Catalogue;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;

namespace FastenerStudio.App;

/// <param name="Imported">When the PDF was read; null for the copy built into the program, or none.</param>
internal sealed record CatalogueState(bool Loaded, int Count, DateTime? Imported, IReadOnlyList<CatalogueChapter> Chapters);

/// <summary>
/// The SKF catalogue: what was last read from the owner's own PDF, kept as bearings\skf-catalogue.csv next to
/// the settings file, and failing that the copy built into the program from data\skf-catalogue.csv. That file
/// is not in the repository, so only a build on a computer that has it carries a catalogue.
/// </summary>
internal sealed class CatalogueStore(UserSettingsStore settings) : IDisposable
{
    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _importing = new(1, 1);
    private readonly Lazy<CatalogueIndex?> _builtIn = new(BuiltIn);
    private (DateTime Written, CatalogueIndex? Index) _cached;

    private string FilePath => Path.Combine(settings.Folder, "bearings", "skf-catalogue.csv");

    public void Dispose() => _importing.Dispose();

    public CatalogueState State()
    {
        var (index, imported) = Current();
        return index is null
            ? new CatalogueState(false, 0, null, [])
            : new CatalogueState(true, index.Count, imported, index.Chapters());
    }

    /// <summary>Null when there is no catalogue at all.</summary>
    public CatalogueIndex? Index() => Current().Index;

    /// <summary>A damaged file is passed over (reading the PDF again mends it).</summary>
    private (CatalogueIndex? Index, DateTime? Imported) Current()
    {
        lock (_lock)
        {
            try
            {
                UpdateOldFile();
                if (File.Exists(FilePath))
                {
                    var written = File.GetLastWriteTimeUtc(FilePath);
                    if (_cached.Written != written)
                    {
                        using var file = File.OpenText(FilePath);
                        _cached = (written, new CatalogueIndex(CatalogueCsv.Read(file)));
                    }

                    return (_cached.Index, written.ToLocalTime());
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or JsonException)
            {
            }

            return (_builtIn.Value, null);
        }
    }

    /// <summary>A catalogue read by an earlier version was kept as JSON: write it as CSV, dated as it was.</summary>
    private void UpdateOldFile()
    {
        var old = Path.ChangeExtension(FilePath, ".json");
        if (File.Exists(FilePath) || !File.Exists(old))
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
            Save(catalogue);
            File.SetLastWriteTimeUtc(FilePath, File.GetLastWriteTimeUtc(old));
        }
    }

    private void Save(BearingCatalogue catalogue)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var fresh = FilePath + ".new";
        // With a byte order mark, so a spreadsheet shows the catalogue's symbols
        using (var file = new StreamWriter(fresh, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)))
        {
            CatalogueCsv.Write(catalogue, file);
        }

        File.Move(fresh, FilePath, overwrite: true);
    }

    private static CatalogueIndex? BuiltIn()
    {
        using var stream = typeof(CatalogueStore).Assembly.GetManifestResourceStream("skf-catalogue.csv");
        if (stream is null)
        {
            return null;
        }

        using var file = new StreamReader(stream);
        return new CatalogueIndex(CatalogueCsv.Read(file));
    }

    /// <summary>Reads a catalogue PDF, keeping the last one if this one gives nothing.</summary>
    /// <returns>Why it couldn't be used, or null.</returns>
    public async Task<string?> Import(Stream pdf, CancellationToken cancel)
    {
        if (!await _importing.WaitAsync(0, cancel))
        {
            return "A catalogue is already being read.";
        }

        var upload = Path.Combine(Path.GetTempPath(), $"FastenerStudio-{Guid.NewGuid():N}.pdf");
        try
        {
            await using (var file = File.Create(upload))
            {
                await pdf.CopyToAsync(file, cancel);
            }

            var catalogue = await Task.Run(() => Read(upload), cancel);
            if (catalogue.Count() == 0)
            {
                return "No bearing tables were found. Choose SKF's \"Rolling bearings\" catalogue PDF.";
            }

            lock (_lock)
            {
                Save(catalogue);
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

    private static BearingCatalogue Read(string path)
    {
        using var document = PdfDocument.Open(path);
        return CatalogueReader.Read(document.NumberOfPages, number =>
            [.. document.GetPage(number).GetWords(NearestNeighbourWordExtractor.Instance)
                .Select(w => new PageWord(w.Text, w.BoundingBox.Left, w.BoundingBox.Bottom))]);
    }
}
