using FastenerStudio.Core.Batch;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Pdm;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

public sealed class PdmTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("fsvault").FullName;

    public void Dispose()
    {
        foreach (var file in Directory.GetFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, recursive: true);
    }

    private PdmConfig Config() => new("TestVault", _root, "FastLib batch", "PartNumber", "Description", "Material", "Standard");

    private static BatchItem Washer() =>
        BatchPlanner.Plan(new BatchRequest(new FastenerRequest("iso7089", "M10", Pitch: 1, Length: 33, ThreadMode: ThreadMode.None), false, "M10", "M10"))
            .Single();

    private string PathOf(BatchItem item) => BatchRunner.PathFor(_root, item);

    /// <summary>A vault that keeps its files in a list and the disk's read-only flag as PDM does.</summary>
    private sealed class FakeVault : IVaultAdapter
    {
        public HashSet<string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> LockedBy { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Calls { get; } = [];

        public Dictionary<string, string> LastVariables { get; private set; } = [];

        public string? LastComment { get; private set; }

        public bool FailCheckIn { get; init; }

        public bool FailAdd { get; set; }

        public bool AddsWhollyOrNotAtAll { get; init; }

        public string? Refusal { get; init; }

        public VaultStatus Connect(string vaultName) => new(true, "ok", vaultName, "");

        public VaultFileInfo Inspect(string path)
        {
            Calls.Add("inspect");
            if (!Files.Contains(path))
            {
                return VaultFileInfo.NotInVault;
            }

            return LockedBy.TryGetValue(path, out var who)
                ? new VaultFileInfo(true, who, who == "me")
                : new VaultFileInfo(true) { Refusal = Refusal };
        }

        public void CheckOut(string path)
        {
            Calls.Add("checkout");
            LockedBy[path] = "me";
            File.SetAttributes(path, FileAttributes.Normal);
        }

        public void UndoCheckOut(string path)
        {
            Calls.Add("undo");
            LockedBy.Remove(path);
            File.SetAttributes(path, FileAttributes.ReadOnly);
        }

        public string? CheckIn(string path, IReadOnlyDictionary<string, string> variables, string comment)
        {
            Calls.Add("checkin");
            if (FailCheckIn)
            {
                throw new VaultException("no permission");
            }

            LastVariables = new Dictionary<string, string>(variables);
            LastComment = comment;
            LockedBy.Remove(path);
            File.SetAttributes(path, FileAttributes.ReadOnly);
            return null;
        }

        public string? AddFile(string path, IReadOnlyDictionary<string, string> variables, string comment)
        {
            Calls.Add("add");
            if (FailAdd)
            {
                throw new VaultException("the server can't be reached");
            }

            LastVariables = new Dictionary<string, string>(variables);
            LastComment = comment;
            Files.Add(path);
            File.SetAttributes(path, FileAttributes.ReadOnly);
            return null;
        }
    }

    private BatchItemResult Process(BatchTests.FakeCad cad, FakeVault vault, BatchItem item, bool replace, PdmConfig? config = null) =>
        BatchRunner.Process(cad, item, _root, replace, new PdmSession(vault, config ?? Config()));

    /// <summary>A part already in the vault: on the disk, read-only, as PDM leaves a checked-in file.</summary>
    private FakeVault VaultWith(BatchItem item, string? lockedBy = null)
    {
        var vault = new FakeVault();
        var path = PathOf(item);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "old");
        vault.Files.Add(path);
        if (lockedBy is null)
        {
            File.SetAttributes(path, FileAttributes.ReadOnly);
        }
        else
        {
            vault.LockedBy[path] = lockedBy;
        }

        return vault;
    }

    [Fact]
    public void A_new_part_is_saved_and_added_with_its_card_variables()
    {
        var item = Washer();
        var vault = new FakeVault();
        var result = Process(new BatchTests.FakeCad(), vault, item, replace: false);

        Assert.Equal(BatchOutcome.Created, result.Outcome);
        Assert.Equal(["inspect", "add"], vault.Calls);
        Assert.Contains(PathOf(item), vault.Files);
        Assert.Equal("FastLib batch", vault.LastComment);
        Assert.Equal(Path.GetFileNameWithoutExtension(item.FileName), vault.LastVariables["PartNumber"]);
        Assert.StartsWith("PLAIN WASHER", vault.LastVariables["Description"], StringComparison.OrdinalIgnoreCase);
        Assert.Equal("ISO 7089", vault.LastVariables["Standard"]);
        Assert.True(vault.LastVariables.ContainsKey("Material"));
    }

    [Fact]
    public void A_part_in_the_vault_is_checked_out_replaced_and_checked_in_in_that_order()
    {
        var item = Washer();
        var vault = VaultWith(item);
        var result = Process(new BatchTests.FakeCad(), vault, item, replace: true);

        Assert.Equal(BatchOutcome.Replaced, result.Outcome);
        Assert.Equal(["inspect", "checkout", "checkin"], vault.Calls);
        Assert.Equal("new", File.ReadAllText(PathOf(item)));
        Assert.Empty(vault.LockedBy);
    }

    [Fact]
    public void Without_replacing_a_part_in_the_vault_is_left_alone()
    {
        var item = Washer();
        var vault = VaultWith(item);
        var cad = new BatchTests.FakeCad();
        var result = Process(cad, vault, item, replace: false);

        Assert.Equal(BatchOutcome.SkippedExists, result.Outcome);
        Assert.Equal(["inspect"], vault.Calls);
        Assert.Equal(0, cad.Builds);
    }

    [Fact]
    public void A_part_checked_out_by_someone_else_is_never_touched_or_even_built()
    {
        var item = Washer();
        var vault = VaultWith(item, lockedBy: "Sam");
        var cad = new BatchTests.FakeCad();
        var result = Process(cad, vault, item, replace: true);

        Assert.Equal(BatchOutcome.ReadOnly, result.Outcome);
        Assert.Contains("Sam", result.Message, StringComparison.Ordinal);
        Assert.Equal(["inspect"], vault.Calls);
        Assert.Equal(0, cad.Builds);
        Assert.Equal("old", File.ReadAllText(PathOf(item)));
    }

    [Fact]
    public void A_part_that_fails_the_geometry_check_is_never_checked_out()
    {
        var item = Washer();
        var vault = VaultWith(item);
        var result = Process(new BatchTests.FakeCad { VolumeFactor = 1.5 }, vault, item, replace: true);

        Assert.Equal(BatchOutcome.Failed, result.Outcome);
        Assert.Equal(["inspect"], vault.Calls);
        Assert.Equal("old", File.ReadAllText(PathOf(item)));
    }

    [Fact]
    public void A_save_that_fails_gives_the_check_out_back()
    {
        var item = Washer();
        var vault = VaultWith(item);
        var result = Process(new BatchTests.FakeCad { SaveStatus = CadSaveStatus.Failed }, vault, item, replace: true);

        Assert.Equal(BatchOutcome.Failed, result.Outcome);
        Assert.Equal(["inspect", "checkout", "undo"], vault.Calls);
        Assert.Empty(vault.LockedBy);
    }

    [Fact]
    public void A_failed_check_in_is_reported_and_the_file_stays_checked_out_with_its_new_content()
    {
        var item = Washer();
        var vault = new FakeVault { FailCheckIn = true };
        var path = PathOf(item);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "old");
        vault.Files.Add(path);
        File.SetAttributes(path, FileAttributes.ReadOnly);

        var result = Process(new BatchTests.FakeCad(), vault, item, replace: true);

        Assert.Equal(BatchOutcome.Failed, result.Outcome);
        Assert.Contains("check-in failed", result.Message, StringComparison.Ordinal);
        Assert.Contains("no permission", result.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("undo", vault.Calls);
        Assert.Equal("new", File.ReadAllText(path));
    }

    [Fact]
    public void A_new_part_that_could_not_be_added_is_made_by_the_next_run()
    {
        var item = Washer();
        var vault = new FakeVault { FailAdd = true, AddsWhollyOrNotAtAll = true };
        var cad = new BatchTests.FakeCad();

        var failed = Process(cad, vault, item, replace: false);
        Assert.Equal(BatchOutcome.Failed, failed.Outcome);
        Assert.Contains("Not kept", failed.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(PathOf(item)));

        vault.FailAdd = false;
        Assert.Equal(BatchOutcome.Created, Process(cad, vault, item, replace: false).Outcome);
    }

    [Theory]
    [InlineData(true, true)] // it was there before, so it isn't this program's to delete
    [InlineData(false, false)] // this vault may hold half of it
    public void A_part_that_could_not_be_added_is_kept_where_deleting_it_could_lose_something(bool there, bool wholly)
    {
        var item = Washer();
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(item))!);
        if (there)
        {
            File.WriteAllText(PathOf(item), "old");
        }

        var result = Process(new BatchTests.FakeCad(), new FakeVault { FailAdd = true, AddsWhollyOrNotAtAll = wholly }, item, replace: true);
        Assert.Equal(BatchOutcome.Failed, result.Outcome);
        Assert.Equal("new", File.ReadAllText(PathOf(item)));
    }

    [Fact]
    public async Task Released_parts_are_left_alone_however_many_in_a_row()
    {
        var items = BatchPlanner.Plan(new BatchRequest(new FastenerRequest("iso7089", "M5"), false, "M5", "M20"));
        Assert.True(items.Count > BatchJob.MaxConsecutiveFailures);
        var vault = new FakeVault { Refusal = "It is Released in the vault." };
        vault.Files.UnionWith(items.Select(PathOf));
        var cad = new BatchTests.FakeCad();

        var job = new BatchJob(items, _root, replaceExisting: true, new PdmSession(vault, Config()));
        await job.RunAsync(work => Task.FromResult(work(cad)));

        Assert.Equal(BatchState.Finished, job.Progress.State);
        Assert.Equal(items.Count, job.Progress.Counts.ReadOnly);
        Assert.All(job.Progress.Problems, p => Assert.Contains("Released", p.Message, StringComparison.Ordinal));
        Assert.Equal(0, cad.Builds);
    }

    [Fact]
    public void A_folder_outside_the_vault_is_refused_before_anything_is_built()
    {
        var item = Washer();
        var vault = new FakeVault();
        var cad = new BatchTests.FakeCad();
        var elsewhere = Config() with { VaultRoot = Path.Combine(_root, "vault-only") };
        var result = Process(cad, vault, item, replace: false, elsewhere);

        Assert.Equal(BatchOutcome.Failed, result.Outcome);
        Assert.Contains("not inside the vault", result.Message, StringComparison.Ordinal);
        Assert.Equal(0, cad.Builds);
        Assert.Empty(vault.Calls);
    }

    [Fact]
    public void Only_the_card_variables_that_have_names_are_filled()
    {
        var item = Washer();
        var vault = new FakeVault();
        var config = Config() with { DescriptionVariable = null, MaterialVariable = "", StandardVariable = " " };
        Process(new BatchTests.FakeCad(), vault, item, replace: false, config);

        Assert.Equal(["PartNumber"], vault.LastVariables.Keys);
    }

    [Fact]
    public void The_plan_counts_what_a_batch_would_add_check_out_and_leave()
    {
        var items = BatchPlanner.Plan(new BatchRequest(new FastenerRequest("iso7089", "M10", Pitch: 1, ThreadMode: ThreadMode.None), false, "M8", "M12"));
        Assert.True(items.Count >= 3);
        var vault = new FakeVault();
        var path0 = PathOf(items[0]);
        var path1 = PathOf(items[1]);
        vault.Files.Add(path0);
        vault.Files.Add(path1);
        vault.LockedBy[path1] = "Sam";

        var plan = new PdmSession(vault, Config()).Plan(items, _root);

        Assert.Equal(items.Count - 2, plan.Add);
        Assert.Equal(1, plan.CheckOut);
        Assert.Equal(1, plan.LockedByOthers);
        Assert.Equal(0, plan.Outside);
        Assert.Contains("Sam", Assert.Single(plan.LockedList), StringComparison.Ordinal);
        Assert.False(plan.Limited);
    }

    [Fact]
    public void A_path_is_inside_the_vault_only_under_its_folder()
    {
        var session = new PdmSession(new FakeVault(), Config());

        Assert.True(session.IsInsideVault(Path.Combine(_root, "a", "b.SLDPRT")));
        Assert.False(session.IsInsideVault(_root + "-other" + Path.DirectorySeparatorChar + "b.SLDPRT"));
        Assert.False(session.IsInsideVault(Path.Combine(_root, "..", "b.SLDPRT")));
    }
}
