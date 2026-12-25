using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Library;
using Xunit;

namespace FastenerStudio.Core.Tests;

public class LibraryTests
{
    private static readonly string Base = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "fastlib-lib-test"));

    private static string P(params string[] parts) => Path.Combine([Base, .. parts]);

    [Fact]
    public void ProgramLibrary_SitsBesideTheProgram_WithFastLibFolderAndProfiles()
    {
        var paths = LibraryPaths.InProgram(P("App"));
        Assert.Equal(P("App", "FastLib Library"), paths.Root);
        Assert.Equal(P("App", "FastLib Library", "FastLib"), paths.DesignLibraryEntry);
        Assert.Equal(P("App", "FastLib Library", "FastLib", "Parts"), paths.Parts);
        Assert.Equal(P("App", "FastLib Library", "Weldment Profiles"), paths.WeldmentProfiles);
        Assert.All(paths.All, f => Assert.StartsWith(paths.Root, f, StringComparison.Ordinal));
    }

    [Fact]
    public void VaultLibrary_IsInsideTheVaultFolder()
    {
        Assert.Equal(P("Vault", "FastLib Library"), LibraryPaths.InVault(P("Vault"), null).Root);
        Assert.Equal(P("Vault", "Library", "Std"), LibraryPaths.InVault(P("Vault"), Path.Combine("Library", "Std")).Root);
        Assert.Equal(P("Vault", "Lib"), LibraryPaths.InVault(P("Vault"), P("Vault", "Lib")).Root);
    }

    [Fact]
    public void Added_AppendsOnce_AndKeepsTheRestInOrder()
    {
        IReadOnlyList<string> current = [P("SW", "design library"), P("Mine")];
        var after = FileLocations.Added(current, P("Lib", "Design Library"));
        Assert.Equal([P("SW", "design library"), P("Mine"), P("Lib", "Design Library")], after);
        Assert.Equal(after, FileLocations.Added(after, P("LIB", "design library") + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void Plan_ChangesOnlyWhatIsMissing()
    {
        var paths = LibraryPaths.At(P("Lib"));
        var current = new Dictionary<string, IReadOnlyList<string>>
        {
            [FileLocations.DesignLibrary] = [P("SW", "design library")],
            [FileLocations.WeldmentProfiles] = [P("SW", "weldment profiles"), paths.WeldmentProfiles],
        };
        var plan = FileLocations.Plan(paths, current);
        Assert.True(plan[0].Changes);
        Assert.Equal(paths.DesignLibraryEntry, plan[0].After[^1]);
        Assert.False(plan[1].Changes);
    }

    [Fact]
    public void SplitAndJoin_RoundTripTheCadText()
    {
        Assert.Equal([@"C:\A", @"D:\B C"], FileLocations.Split(@" C:\A;;D:\B C; "));
        Assert.Equal(@"C:\A;D:\B C", FileLocations.Join(FileLocations.Split(@"C:\A;D:\B C")));
        Assert.Empty(FileLocations.Split(null));
    }
}

public class LibraryBesideSolidWorksTests
{
    private static readonly string Base = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "fastlib-sw-test"));

    [Fact]
    public void NextTo_PutsTheLibraryInTheSameParent()
    {
        var own = Path.Combine(Base, "SOLIDWORKS 2026", "Design Library");
        var paths = LibraryPaths.NextTo(own + Path.DirectorySeparatorChar);
        Assert.Equal(Path.Combine(Base, "SOLIDWORKS 2026", "FastLib Library"), paths.Root);
    }

    [Fact]
    public void Default_TakesTheEntryNamedDesignLibrary()
    {
        var deck = Path.Combine(Base, "Deck");
        var own = Path.Combine(Base, "SW", "design library");
        Assert.Equal(own, FileLocations.Default([deck, own]));
        Assert.Equal(deck, FileLocations.Default([deck]));
        Assert.Null(FileLocations.Default([]));
    }
}

public class LibraryTabTests
{
    private static readonly string Vault = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "fastlib-tab-test"));

    /// <summary>The page's own list of tabs, so that a tab renamed there, or a group moved, is noticed here.</summary>
    private static string Page([CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "web", "src", "App.tsx"));

    [Fact]
    public void Every_tab_that_makes_parts_has_a_folder_of_its_name()
    {
        var page = Page();
        var tabs = Regex.Matches(page[page.IndexOf("const TABS", StringComparison.Ordinal)..page.IndexOf("const FASTENER_TABS", StringComparison.Ordinal)],
            @"\{ id: '(\w+)', label: '([^']+)' \}").ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        Assert.Equal(["bearings", "bolts", "gears", "macros", "manage", "misc", "nuts", "profiles"], tabs.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(tabs.Where(t => t.Key is not ("macros" or "manage")).Select(t => (t.Key, t.Value)), LibraryTab.All.Select(t => (t.Page, t.Label)).OrderBy(t => tabs.Keys.ToList().IndexOf(t.Page)));

        var library = LibraryPaths.InPdmLite(Vault, null);
        foreach (var tab in LibraryTab.All)
        {
            Assert.Equal(Path.Combine(Vault, "Hardware", tabs[tab.Page]), library.For(tab));
        }

        Assert.Equal(library.WeldmentProfiles, library.For(LibraryTab.Weldments));
        Assert.Equal(library.Bearings, library.For(LibraryTab.Bearings));
        Assert.Equal(1 + LibraryTab.All.Count, library.All.Count);
    }

    [Fact]
    public void Every_fastener_goes_in_the_folder_of_the_tab_that_offers_it()
    {
        var page = Page();
        var offered = Regex.Matches(page, @"\{ id: '(\w+)', groups: \[([^\]]+)\]")
            .SelectMany(m => Regex.Matches(m.Groups[2].Value, "'([^']+)'").Select(g => (Group: g.Groups[1].Value, Page: m.Groups[1].Value)))
            .ToDictionary(g => g.Group, g => g.Page);
        Assert.Equal(5, offered.Count);
        offered["Pins"] = "misc"; // MiscHardwarePage
        foreach (var type in FastenerTypes.All)
        {
            Assert.Equal(offered[type.Group], LibraryTab.For(type).Page);
        }
    }

    [Fact]
    public void Without_a_folder_for_each_tab_the_parts_stay_together()
    {
        var library = LibraryPaths.At(Vault);
        Assert.Equal(library.Parts, library.For(LibraryTab.Nuts));
        Assert.Equal(library.Bearings, library.For(LibraryTab.Bearings));
        Assert.Equal(library.WeldmentProfiles, library.For(LibraryTab.Weldments));
    }
}

/// <summary>SOLIDWORKS' lists with the library in the vault. Its paths are Windows paths, whatever runs the tests.</summary>
public class VaultLocationsTests
{
    private const string Own = @"C:\ProgramData\SolidWorks\SOLIDWORKS 2026\Design Library";
    private const string Earlier = @"C:\ProgramData\SolidWorks\SOLIDWORKS 2026\FastLib Library\FastLib";
    private const string Mine = @"C:\Users\k\Documents\SOLIDWORKS\Deck";
    private static readonly string[] Cad = [@"C:\ProgramData\SolidWorks", @"C:\Program Files\SOLIDWORKS Corp"];
    private static readonly LibraryPaths Library = LibraryPaths.InPdmLite(Path.GetTempPath(), null);
    private static readonly Dictionary<string, IReadOnlyList<string>> Now = new()
    {
        [FileLocations.DesignLibrary] = [Own, Mine, Earlier],
        [FileLocations.WeldmentProfiles] = [@"C:\ProgramData\SolidWorks\SOLIDWORKS 2026\weldment profiles\"],
    };

    private static VaultLocationsBackup Backup(params string[] added) =>
        new(Now.ToDictionary(n => n.Key, n => n.Value.ToArray()), new Dictionary<string, string[]> { [FileLocations.DesignLibrary] = added });

    [Fact]
    public void The_vault_takes_the_place_of_all_but_what_somebody_added()
    {
        var plan = FileLocations.PlanVault(Library, Now, null, null, Cad);
        Assert.Equal([Library.Root, Mine], plan[0].After);
        Assert.Equal([Library.WeldmentProfiles], plan[1].After);
        Assert.Equal([(Own, FolderOrigin.Cad, false), (Mine, FolderOrigin.Own, true), (Earlier, FolderOrigin.FastLib, false)],
            plan[0].Outside.Select(o => (o.Path, o.Origin, o.Keep)));
    }

    [Fact]
    public void What_is_ticked_stays_and_a_second_time_offers_the_same_folders()
    {
        var keep = new Dictionary<string, string[]> { [FileLocations.DesignLibrary] = [Own, @"D:\Never listed"] };
        var after = FileLocations.PlanVault(Library, Now, null, keep, Cad)[0].After;
        Assert.Equal([Library.Root, Own], after);

        var again = FileLocations.PlanVault(Library, new Dictionary<string, IReadOnlyList<string>> { [FileLocations.DesignLibrary] = after },
            Backup(Library.Root), null, Cad)[0];
        Assert.False(again.Changes);
        Assert.Equal([(Own, true), (Mine, false), (Earlier, false)], again.Outside.Select(o => (o.Path, o.Keep)));
    }

    [Fact]
    public void Another_folder_in_the_vault_takes_the_place_of_the_first()
    {
        var plan = FileLocations.PlanVault(Library, new Dictionary<string, IReadOnlyList<string>> { [FileLocations.DesignLibrary] = [@"C:\Vault\Old", Mine] },
            Backup(@"C:\Vault\Old"), null, Cad)[0];
        Assert.Equal([Library.Root, Mine], plan.After);
    }

    [Fact]
    public void Put_back_is_exactly_what_was_there_and_what_was_added_since()
    {
        var backup = Backup(@"C:\Vault\Hardware");
        Assert.Equal([Own, Mine, Earlier], FileLocations.PutBack(FileLocations.DesignLibrary, [@"C:\Vault\Hardware\", Mine], backup));
        Assert.Equal([Own, Mine, Earlier, @"D:\New"], FileLocations.PutBack(FileLocations.DesignLibrary, [@"C:\Vault\Hardware", Mine, @"D:\New"], backup));
    }
}
