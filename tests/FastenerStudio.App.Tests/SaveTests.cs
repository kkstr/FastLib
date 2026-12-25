using System.Text.Json.Nodes;
using FastenerStudio.Core.Batch;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Pdm;

namespace FastenerStudio.App.Tests;

public class SaveTests
{
    [Fact]
    public async Task A_part_is_checked_in_and_replaced()
    {
        await using var host = await Host.Start();
        var (saved, name) = await host.SaveBolt();
        Assert.Equal("Saved", (string?)saved["status"]);
        Assert.Equal("Exists", (string?)(await host.SaveBolt()).Answer["status"]);
        Assert.Equal("Saved", (string?)(await host.SaveBolt(overwrite: true)).Answer["status"]);
        Assert.Equal((2, false), (host.Vault.Versions(name), host.Vault.IsOut(name)));
    }

    [Theory]
    [InlineData("my own work", "ReadOnly")]
    [InlineData(null, "Saved")] // taken out, but nothing done to it
    public async Task Ones_own_changes_are_never_replaced(string? change, string status)
    {
        await using var host = await Host.Start();
        var (_, name) = await host.SaveBolt();
        var before = host.Vault.Latest(name);
        host.Vault.TakeOutAndChange(name, change);

        var batch = new { batch = new { template = new { typeId = "iso4014", size = "M10", length = 60, grade = "8.8" }, fromSize = "M10", toSize = "M10" }, folder = host.Bolts };
        var plan = (await host.Post("/batch/plan", batch))["vault"]!["plan"]!;
        Assert.Equal(change is null ? (1, 0) : (0, 1), ((int)plan["checkOut"]!, (int)plan["refused"]!));

        var (answer, _) = await host.SaveBolt(overwrite: true);
        Assert.Equal(status, (string?)answer["status"]);
        if (change is not null)
        {
            Assert.Contains("checked out to you here, with changes", (string?)answer["message"], StringComparison.Ordinal);
            Assert.Contains("with changes", (string?)plan["refusedList"]![0], StringComparison.Ordinal);
            Assert.Equal(change, await File.ReadAllTextAsync(Path.Combine(host.Bolts, name)));
            Assert.Equal((before, true), (host.Vault.Latest(name), host.Vault.IsOut(name)));
        }
    }

    [Fact]
    public async Task Ones_own_changes_are_not_replaced_without_a_check_in_either()
    {
        await using var host = await Host.Start();
        var (_, name) = await host.SaveBolt();
        var path = Path.Combine(host.Bolts, name);
        host.Vault.TakeOutAndChange(name, null);
        Assert.Equal("Saved", (string?)(await host.SaveBolt(overwrite: true, checkIn: false)).Answer["status"]);
        Assert.Equal("Saved", (string?)(await host.SaveBolt(overwrite: true, checkIn: false)).Answer["status"]); // its own, not the owner's

        await File.WriteAllTextAsync(path, "my own work");
        foreach (var away in new[] { false, true })
        {
            host.Vault.Away = away;
            var (answer, _) = await host.SaveBolt(overwrite: true, checkIn: false);
            Assert.Equal("ReadOnly", (string?)answer["status"]);
            Assert.Contains(away ? "can't be asked" : "with changes", (string?)answer["message"], StringComparison.Ordinal);
            Assert.Equal("my own work", await File.ReadAllTextAsync(path));
        }

        Assert.Equal((1, true), (host.Vault.Versions(name), host.Vault.IsOut(name)));
    }

    [Fact]
    public async Task What_could_not_be_checked_in_may_be_checked_in_again_until_somebody_changes_it()
    {
        await using var host = await Host.Start();
        var (_, name) = await host.SaveBolt();
        host.Vault.CheckInFails = "The server is gone";
        Assert.True((bool)(await host.SaveBolt(overwrite: true)).Answer["checkInFailed"]!);
        Assert.Equal("Saved", (string?)(await host.SaveBolt(overwrite: true)).Answer["status"]);
        Assert.Equal((2, false), (host.Vault.Versions(name), host.Vault.IsOut(name)));

        host.Vault.CheckInFails = "The server is gone";
        await host.SaveBolt(overwrite: true);
        await File.WriteAllTextAsync(Path.Combine(host.Bolts, name), "my own work");
        Assert.Equal("ReadOnly", (string?)(await host.SaveBolt(overwrite: true)).Answer["status"]);
    }

    [Fact]
    public async Task A_save_that_dies_halfway_after_a_failed_check_in_does_not_block_the_part()
    {
        await using var host = await Host.Start();
        var (_, name) = await host.SaveBolt();
        host.Vault.CheckInFails = "The server is gone";
        await host.SaveBolt(overwrite: true);

        host.Cad.DiesSaving = true;
        await host.SaveBolt(overwrite: true, status: 502);
        Assert.Equal((host.Vault.Latest(name), true), (await File.ReadAllTextAsync(Path.Combine(host.Bolts, name)), host.Vault.IsOut(name)));

        host.Cad.DiesSaving = false;
        Assert.Equal("Saved", (string?)(await host.SaveBolt(overwrite: true)).Answer["status"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_save_that_dies_halfway_leaves_everything_as_it_was(bool takenOut)
    {
        await using var host = await Host.Start();
        var (_, name) = await host.SaveBolt();
        var path = Path.Combine(host.Bolts, name);
        var before = await File.ReadAllTextAsync(path);
        if (takenOut)
        {
            host.Vault.TakeOutAndChange(name, null);
        }

        host.Cad.DiesSaving = true;
        await host.SaveBolt(overwrite: true, status: 502);
        Assert.Equal((before, takenOut), (await File.ReadAllTextAsync(path), host.Vault.IsOut(name)));

        host.Cad.DiesSaving = false;
        Assert.Equal("Saved", (string?)(await host.SaveBolt(overwrite: true)).Answer["status"]);
    }

    [Fact]
    public async Task A_new_part_whose_save_dies_leaves_no_half_file()
    {
        await using var host = await Host.Start();
        host.Cad.DiesSaving = true;
        await host.SaveBolt(status: 502);
        Assert.Empty(Directory.GetFiles(host.Bolts));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_profile_that_fails_its_test_never_gets_into_the_vault(bool there)
    {
        await using var host = await Host.Start();
        var folder = Path.Combine(host.Root, "vault", "Hardware", "Weldments");
        async Task<(JsonNode Answer, string Path)> Save()
        {
            var part = await host.Post("/profiles/build", new { typeKey = "AU_CHS", size = "26.9 x 2.0" });
            return (await host.Post("/profiles/save", new { documentTitle = (string)part["document"]!, folder, overwrite = there, test = true, checkIn = true }),
                Path.Combine(folder, (string)part["subFolder"]!, (string)part["fileName"]!));
        }

        if (there)
        {
            Assert.True((bool)(await Save()).Answer["test"]!["pass"]!);
        }

        host.Cad.MembersFail = true;
        var (answer, path) = await Save();
        Assert.Equal("Failed", (string?)answer["status"]);
        Assert.Contains("structural member test", (string?)answer["message"], StringComparison.Ordinal);
        Assert.False((bool)answer["test"]!["pass"]!);
        Assert.Equal((there ? 1 : 0, there), (host.Vault.Versions(Path.GetFileName(path)), File.Exists(path)));
        if (there)
        {
            Assert.Equal((host.Vault.Latest(Path.GetFileName(path)), false), (await File.ReadAllTextAsync(path), host.Vault.IsOut(Path.GetFileName(path))));
        }
    }

    [Fact]
    public async Task Stopping_the_program_finishes_the_part_being_made_and_no_more()
    {
        await using var host = await Host.Start();
        using var goOn = new ManualResetEventSlim();
        var builds = 0;
        host.Cad.Building = () =>
        {
            Interlocked.Increment(ref builds);
            goOn.Wait(TimeSpan.FromSeconds(20));
        };
        await host.Post("/batch/start", new
        {
            batch = new { template = new { typeId = "iso4014", size = "M10", grade = "8.8" }, fromSize = "M10", toSize = "M10" },
            folder = host.Bolts,
        });
        await Host.Until(() => Volatile.Read(ref builds) == 1);
        var stopped = host.Stop();
        Assert.NotSame(stopped, await Task.WhenAny(stopped, Task.Delay(500)));
        goOn.Set();
        await stopped;
        var name = Path.GetFileName(Assert.Single(Directory.GetFiles(host.Bolts)));
        Assert.Equal((1, 1, false), (builds, host.Vault.Versions(name), host.Vault.IsOut(name)));
    }

    [Fact]
    public async Task A_batch_waits_as_long_for_SOLIDWORKS_as_the_check_in_in_it_may_take()
    {
        var session = new PdmSession(new PdmLiteVault((_, _, _) => ""), new PdmConfig("", "", ""));
        Assert.True(BatchService.LimitFor(new BatchJob([], "", false, session)) > PdmLiteVault.Timeout);
        Assert.Equal(CadWorker.Timeout, BatchService.LimitFor(new BatchJob([], "", false)));

        using var cad = new CadWorker(new FakeCad());
        var slow = await Assert.ThrowsAsync<CadException>(() => cad.Invoke(_ =>
        {
            Thread.Sleep(500);
            return 0;
        }, TimeSpan.FromMilliseconds(50)));
        Assert.IsType<TimeoutException>(slow.InnerException);
    }

    [Fact]
    public async Task Other_sites_can_neither_change_nor_frame_the_page()
    {
        await using var host = await Host.Start(vault: false);
        async Task<HttpResponseMessage> Send(HttpMethod method, string header, string value)
        {
            using var request = new HttpRequestMessage(method, "/api/settings") { Headers = { { header, value } } };
            return await host.Http.SendAsync(request);
        }

        Assert.Equal(403, (int)(await Send(HttpMethod.Post, "Origin", "http://example.com")).StatusCode);
        Assert.Equal(400, (int)(await Send(HttpMethod.Get, "Host", "example.com")).StatusCode);
        using var own = await Send(HttpMethod.Get, "Host", LocalOnly.Name);
        Assert.Equal(200, (int)own.StatusCode);
        Assert.Equal("DENY", Assert.Single(own.Headers.GetValues("X-Frame-Options")));
        Assert.Equal("frame-ancestors 'none'", Assert.Single(own.Headers.GetValues("Content-Security-Policy")));
    }
}
