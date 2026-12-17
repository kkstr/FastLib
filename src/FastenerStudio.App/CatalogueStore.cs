using System.Text.Json;
using FastenerStudio.Core.Bearings.Catalogue;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;

namespace FastenerStudio.App;

/// <param name="Imported">When the PDF was read; null until one has been.</param>
internal sealed record CatalogueState(bool Loaded, int Count, DateTime? Imported, IReadOnlyList<CatalogueChapter> Chapters);

/// <summary>
/// The owner's copy of the SKF catalogue, read from their own PDF into bearings\skf-catalogue.json next to
/// the settings file. Nothing from it is ever part of the program.
/// </summary>
internal sealed class CatalogueStore(UserSettingsStore settings) : IDisposable
{
    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _importing = new(1, 1);
    private (DateTime Written, CatalogueIndex? Index) _cached;

    private string FilePath => Path.Combine(settings.Folder, "bearings", "skf-catalogue.json");

    public void Dispose() => _importing.Dispose();

    public CatalogueState State()
    {
        var index = Index();
        return index is null
            ? new CatalogueState(false, 0, null, [])
            : new CatalogueState(true, index.Count, File.GetLastWriteTime(FilePath), index.Chapters());
    }

    /// <summary>Null when no catalogue has been read, or the file is damaged (reading the PDF again mends it).</summary>
    public CatalogueIndex? Index()
    {
        lock (_lock)
        {
            if (!File.Exists(FilePath))
            {
                return null;
            }

            var written = File.GetLastWriteTimeUtc(FilePath);
            if (_cached.Written != written)
            {
                try
                {
                    using var file = File.OpenRead(FilePath);
                    var catalogue = JsonSerializer.Deserialize<BearingCatalogue>(file);
                    _cached = (written, catalogue is null ? null : new CatalogueIndex(catalogue));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    return null;
                }
            }

            return _cached.Index;
        }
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

            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var fresh = FilePath + ".new";
            await using (var file = File.Create(fresh))
            {
                await JsonSerializer.SerializeAsync(file, catalogue, cancellationToken: cancel);
            }

            File.Move(fresh, FilePath, overwrite: true);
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
