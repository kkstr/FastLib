using FastenerStudio.Core.Batch;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Preview;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

public sealed class BatchTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("fsbatch").FullName;

    public void Dispose()
    {
        foreach (var file in Directory.GetFiles(_folder))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_folder, recursive: true);
    }

    private static BatchRequest Request(string type, string? from = null, string? to = null, bool fine = false,
        Dictionary<string, double>? dims = null) =>
        new(new FastenerRequest(type, "M10", Pitch: 1, Length: 33, ThreadMode: ThreadMode.None, Dimensions: dims), fine, from, to);

    private static BatchItem Washer() => BatchPlanner.Plan(Request("iso7089", "M10", "M10")).Single();

    private string Existing(BatchItem item, bool readOnly = false)
    {
        var path = BatchRunner.PathFor(_folder, item);
        File.WriteAllText(path, "old");
        if (readOnly)
        {
            File.SetAttributes(path, FileAttributes.ReadOnly);
        }

        return path;
    }

    private Task<BatchProgress> Run(FakeCad cad, IReadOnlyList<BatchItem> items, bool replace = false, Action<BatchJob>? during = null)
    {
        var job = new BatchJob(items, _folder, replace);
        return Finish();

        async Task<BatchProgress> Finish()
        {
            await job.RunAsync(work =>
            {
                var result = work(cad);
                during?.Invoke(job);
                return Task.FromResult(result);
            });
            return job.Progress;
        }
    }

    [Fact]
    public void Plan_is_every_size_and_standard_length_with_the_given_settings()
    {
        var items = BatchPlanner.Plan(Request("iso4017", "M5", "M6"));
        // 2d to 10d in standard lengths: M5 10..50, M6 12..60
        Assert.Equal(["ISO4017_M5x0.8x10_8.8.SLDPRT", "ISO4017_M5x0.8x12_8.8.SLDPRT"], items.Take(2).Select(i => i.Label));
        Assert.Equal("ISO4017_M6x1.0x60_8.8.SLDPRT", items[^1].Label);
        Assert.Equal(10 + 11, items.Count);
        Assert.All(items, i => Assert.True(i.Evaluation.IsValid));
        // the template's own pitch, length and overrides are not used
        var custom = BatchPlanner.Plan(Request("iso4017", "M6", "M6", dims: new() { ["k"] = 9 }));
        Assert.All(custom, i => Assert.False(i.Evaluation.IsCustom));
    }

    [Fact]
    public void Fine_pitches_are_added_only_where_there_is_a_fine_standard()
    {
        var plain = BatchPlanner.Plan(Request("iso4032", "M10", "M10"));
        var fine = BatchPlanner.Plan(Request("iso4032", "M10", "M10", fine: true));
        Assert.Single(plain);
        Assert.Equal(["ISO4032_M10x1.5_8.SLDPRT", "ISO8673_M10x1.25_8.SLDPRT", "ISO8673_M10x1.0_8.SLDPRT"],
            fine.Select(i => i.Label));
        Assert.Single(BatchPlanner.Plan(Request("iso4161", "M10", "M10", fine: true)));
    }

    [Fact]
    public void Sizes_default_to_all_and_a_reversed_range_still_works()
    {
        var all = BatchPlanner.Plan(Request("iso7089"));
        Assert.Equal(FastenerTypes.SizesFor(FastenerTypes.Find("iso7089")!).Count, all.Count);
        Assert.Equal(3, BatchPlanner.Plan(Request("iso7089", "M10", "M6")).Count);
        Assert.Equal(2, BatchPlanner.Plan(Request("iso2338", "2", "2.5")).Select(i => i.Evaluation.Pin!.D).Distinct().Count());
    }

    [Fact]
    public async Task Creates_then_closes_every_part()
    {
        var cad = new FakeCad();
        var progress = await Run(cad, BatchPlanner.Plan(Request("iso7089", "M6", "M10")));
        Assert.Equal((BatchState.Finished, 3, 3, 3), (progress.State, progress.Total, progress.Done, progress.Counts.Created));
        Assert.Equal(3, Directory.GetFiles(_folder).Length);
        Assert.Empty(cad.Open);
    }

    [Fact]
    public async Task Existing_files_are_skipped_or_replaced_and_read_only_ones_never_touched()
    {
        var items = BatchPlanner.Plan(Request("iso7089", "M6", "M10"));
        var writable = Existing(items[0]);
        var locked = Existing(items[1], readOnly: true);

        var cad = new FakeCad();
        var skip = await Run(cad, items);
        Assert.Equal((2, 1, 0), (skip.Counts.Skipped, skip.Counts.Created, skip.Counts.Replaced));
        Assert.Equal("old", File.ReadAllText(writable));
        Assert.Equal(1, cad.Builds);

        var replace = await Run(cad, items, replace: true);
        Assert.Equal((2, 1), (replace.Counts.Replaced, replace.Counts.ReadOnly));
        Assert.Equal("new", File.ReadAllText(writable));
        Assert.Equal("old", File.ReadAllText(locked));
        Assert.Equal(3, cad.Builds); // nothing built for the read-only one
        Assert.Equal(new BatchFolderState(0, 2, 1), BatchPlanner.Inspect(items, _folder));
    }

    [Fact]
    public async Task A_file_open_in_cad_is_not_replaced()
    {
        var item = Washer();
        var path = Existing(item);
        var cad = new FakeCad { OpenFile = path };
        var progress = await Run(cad, [item], replace: true);
        Assert.Equal(1, progress.Counts.Failed);
        Assert.Contains("open in", progress.Problems[0].Message, StringComparison.Ordinal);
        Assert.Equal(0, cad.Builds);
    }

    [Fact]
    public async Task A_part_that_fails_the_geometry_check_is_not_saved()
    {
        var cad = new FakeCad { VolumeFactor = 0.9 };
        var progress = await Run(cad, [Washer()]);
        Assert.Equal(1, progress.Counts.Failed);
        Assert.Contains("Geometry check failed", progress.Problems[0].Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(_folder));
        Assert.Empty(cad.Open);
    }

    [Fact]
    public async Task Invalid_combinations_are_reported_without_building()
    {
        // an M3 cone point set screw 3 mm long has no room for its socket
        var tooShort = new BatchItem("short", FastenerCatalog.Evaluate(new FastenerRequest("iso4027", "M3", Length: 3)));
        var cad = new FakeCad();
        var progress = await Run(cad, [tooShort, Washer()]);
        Assert.Equal((1, 1), (progress.Counts.Invalid, progress.Counts.Created));
        Assert.Equal(1, cad.Builds);
    }

    [Fact]
    public async Task Stops_when_cad_goes_away_or_part_after_part_fails()
    {
        var items = BatchPlanner.Plan(Request("iso7089"));
        var gone = await Run(new FakeCad { Fail = true, Connected = false }, items);
        Assert.Equal((BatchState.Stopped, 1), (gone.State, gone.Done));

        var broken = new FakeCad { Fail = true };
        var failing = await Run(broken, items);
        Assert.Equal((BatchState.Stopped, BatchJob.MaxConsecutiveFailures), (failing.State, failing.Done));
        Assert.Empty(broken.Open); // half-built documents are closed
    }

    [Fact]
    public async Task Cancel_stops_after_the_current_part_and_warnings_are_counted_once()
    {
        var items = BatchPlanner.Plan(Request("iso7089"));
        var cad = new FakeCad { Warning = "no material" };
        var progress = await Run(cad, items, during: job =>
        {
            if (cad.Builds == 2)
            {
                job.Cancel();
            }
        });
        Assert.Equal((BatchState.Cancelled, 2), (progress.State, progress.Done));
        Assert.Equal(new BatchWarning("no material", 2), Assert.Single(progress.Warnings));
    }

    /// <summary>Builds "documents" that measure exactly as expected (times VolumeFactor) and saves text files.</summary>
    private sealed class FakeCad : ICadAdapter
    {
        public string Name => "FakeCAD";

        public double VolumeFactor { get; init; } = 1;

        public bool Fail { get; init; }

        public bool Connected { get; init; } = true;

        public string? Warning { get; init; }

        public string? OpenFile { get; init; }

        public int Builds { get; private set; }

        public List<string> Open { get; } = [];

        public CadConnectionInfo GetStatus() => new(Connected, Name, null, "");

        public CadConnectionInfo Connect() => GetStatus();

        public CadBuildResult Build(PartRecipe recipe)
        {
            var title = $"Part{++Builds}";
            Open.Add(title);
            if (Fail)
            {
                throw new CadException("step", "broke") { DocumentTitle = title };
            }

            var expected = recipe.Expected!;
            var measured = new MeasuredGeometry(expected.VolumeMm3!.Value * VolumeFactor, expected.BoundsMm, expected.Bodies, expected.Bodies);
            return new CadBuildResult(title, measured, Warning is null ? [] : [Warning], []);
        }

        public CadSaveResult Save(string documentTitle, string path, bool overwrite)
        {
            File.WriteAllText(path, "new");
            Open[Open.IndexOf(documentTitle)] = Path.GetFileName(path);
            return new(CadSaveStatus.Saved, "Saved", path, Path.GetFileName(path));
        }

        public bool IsOpen(string path) => path == OpenFile;

        public void Close(string documentTitle) => Open.Remove(documentTitle);

        public PreviewMesh GetMesh(string documentTitle) => throw new NotSupportedException();
    }
}
