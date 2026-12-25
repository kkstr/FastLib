using FastenerStudio.Core.Library;

namespace FastenerStudio.App.Tests;

public class LibraryTests
{
    private static string[] Lists(Host host) => [.. host.Cad.Lists[FileLocations.DesignLibrary], "|", .. host.Cad.Lists[FileLocations.WeldmentProfiles]];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Set_up_twice_and_put_back_gives_the_lists_as_they_were_with_what_was_added_since(bool vault)
    {
        await using var host = await Host.Start(vault);
        var before = Lists(host);
        await host.Post("/library/apply", new { });
        await host.Post("/library/apply", new { });
        Assert.NotEqual(before, Lists(host));
        host.Cad.Lists[FileLocations.WeldmentProfiles] = [.. host.Cad.Lists[FileLocations.WeldmentProfiles], "added since"];
        await host.Post("/library/revert", new { });
        Assert.Equal([.. before, "added since"], Lists(host));
        Assert.False((bool)(await host.Get("/library"))["applied"]!);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("{ \"Before\": {", true)]
    [InlineData("null", true)]
    [InlineData("{}", true)]
    [InlineData("", false)]
    [InlineData("null", false)]
    [InlineData("{}", false)]
    public async Task A_damaged_backup_is_reported_and_never_overwritten(string damage, bool vault)
    {
        await using var host = await Host.Start(vault);
        await host.Post("/library/apply", new { });
        var lists = Lists(host);
        var settings = (await host.Get("/settings"))["outputFolder"]?.ToString();
        var backup = vault ? host.Backup : host.BackupWithoutVault;
        await File.WriteAllTextAsync(backup, damage);

        Assert.Contains("damaged", (string?)(await host.Get("/library"))["problem"], StringComparison.Ordinal);
        foreach (var action in (string[])["apply", "revert"])
        {
            Assert.Contains("damaged", (string?)(await host.Post("/library/" + action, new { }, status: 409))["detail"], StringComparison.Ordinal);
        }

        if (vault)
        {
            var notes = (await host.Switch(false))["notes"]!.AsArray();
            Assert.Contains("not put back", (string?)Assert.Single(notes), StringComparison.Ordinal);
        }

        Assert.Equal(damage, await File.ReadAllTextAsync(backup));
        Assert.Equal(lists, Lists(host));
        Assert.Equal(settings, (await host.Get("/settings"))["outputFolder"]?.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_backup_that_cannot_be_written_is_reported_and_nothing_is_changed(bool vault)
    {
        await using var host = await Host.Start(vault);
        var before = Lists(host);
        // A folder where the new copy would be written
        Directory.CreateDirectory((vault ? host.Backup : host.BackupWithoutVault) + ".new");

        var said = await host.Post("/library/apply", new { }, status: 409);
        Assert.Contains("Access", (string?)said["detail"], StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, Lists(host));
    }

    [Fact]
    public async Task A_backup_is_kept_until_everything_is_put_back()
    {
        await using var host = await Host.Start();
        var before = Lists(host);
        await host.Post("/library/apply", new { });
        var kept = await File.ReadAllTextAsync(host.Backup);
        host.Cad.Closed = true;
        await host.Post("/library/revert", new { });
        Assert.Equal(kept, await File.ReadAllTextAsync(host.Backup));
        host.Cad.Closed = false;
        await host.Post("/library/revert", new { });
        Assert.Equal(before, Lists(host));
        Assert.False(File.Exists(host.Backup));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Set_up_does_nothing_when_the_page_showed_another_vault_setting(bool vault)
    {
        await using var host = await Host.Start(vault);
        var before = Lists(host);
        var said = await host.Post("/library/apply", new { expectedInVault = !vault }, status: 409);
        Assert.Contains("Nothing was changed", (string?)said["error"], StringComparison.Ordinal);
        Assert.Equal(before, Lists(host));
        Assert.False(File.Exists(host.Backup) || File.Exists(host.BackupWithoutVault));
        Assert.Equal(vault, (bool)(await host.Post("/library/apply", new { expectedInVault = vault }))["inVault"]!);
    }

    [Fact]
    public async Task A_CSV_without_a_usable_row_leaves_the_sizes_that_were_there()
    {
        await using var host = await Host.Start(vault: false);
        var kept = Path.Combine(host.Root, "settings", "profiles-extra.csv");
        try
        {
            const string Good = "AU_CHS,99.9 x 9.9,,99.9,9.9";
            var state = await host.Post("/profiles/csv", new { text = Good });
            foreach (var bad in (string[])["just some text", "NOPE,1 x 1,,1,1", "// a comment", " \n"])
            {
                var said = await host.Post("/profiles/csv", new { text = bad }, status: 400);
                Assert.Contains("Nothing was changed", (string?)said["error"], StringComparison.Ordinal);
            }

            Assert.Equal(state.ToJsonString(), (await host.Get("/profiles/csv")).ToJsonString());
            Assert.Equal(Good, await File.ReadAllTextAsync(kept));
            Assert.Contains("99.9 x 9.9", (await host.Get("/profiles/types")).ToJsonString(), StringComparison.Ordinal);
        }
        finally
        {
            await host.Post("/profiles/csv/clear", new { });
        }
    }

    [Fact]
    public void A_write_that_is_cut_off_leaves_the_file_that_was_there()
    {
        var folder = Directory.CreateTempSubdirectory("fssafe").FullName;
        var path = Path.Combine(folder, "a.json");
        SafeFile.Write(path, "old");
        using (new FileStream(path + ".new", FileMode.Create, FileAccess.Write, FileShare.None))
        {
            Assert.Throws<IOException>(() => SafeFile.Write(path, "new"));
        }

        Assert.Equal("old", File.ReadAllText(path));
        SafeFile.Write(path, "new");
        Assert.Equal("new", File.ReadAllText(path));
        Directory.Delete(folder, recursive: true);
    }
}
