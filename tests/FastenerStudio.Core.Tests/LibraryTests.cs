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
