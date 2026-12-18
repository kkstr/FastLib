using FastenerStudio.Core.Library;
using Xunit;

namespace FastenerStudio.Core.Tests;

public class LibraryTests
{
    [Fact]
    public void ProgramLibrary_SitsBesideTheProgram_WithDesignLibraryAndProfiles()
    {
        var paths = LibraryPaths.InProgram(@"C:\Apps\FastLib");
        Assert.Equal(@"C:\Apps\FastLib\FastLib Library", paths.Root);
        Assert.Equal(@"C:\Apps\FastLib\FastLib Library\Design Library", paths.DesignLibrary);
        Assert.Equal(@"C:\Apps\FastLib\FastLib Library\Weldment Profiles", paths.WeldmentProfiles);
        Assert.All(paths.All, f => Assert.StartsWith(paths.Root, f, StringComparison.Ordinal));
    }

    [Fact]
    public void VaultLibrary_IsInsideTheVaultFolder()
    {
        Assert.Equal(@"C:\Vault\FastLib Library", LibraryPaths.InVault(@"C:\Vault", null).Root);
        Assert.Equal(@"C:\Vault\Library\Std", LibraryPaths.InVault(@"C:\Vault", @"Library\Std").Root);
        Assert.Equal(@"C:\Vault\Lib", LibraryPaths.InVault(@"C:\Vault", @"C:\Vault\Lib").Root);
    }

    [Fact]
    public void Added_AppendsOnce_AndKeepsTheRestInOrder()
    {
        IReadOnlyList<string> current = [@"C:\SW\design library", @"D:\Mine"];
        var after = FileLocations.Added(current, @"C:\Lib\Design Library");
        Assert.Equal([@"C:\SW\design library", @"D:\Mine", @"C:\Lib\Design Library"], after);
        Assert.Equal(after, FileLocations.Added(after, @"c:\lib\design library\"));
    }

    [Fact]
    public void Plan_ChangesOnlyWhatIsMissing()
    {
        var paths = LibraryPaths.At(@"C:\Lib");
        var current = new Dictionary<string, IReadOnlyList<string>>
        {
            [FileLocations.DesignLibrary] = [@"C:\SW\design library"],
            [FileLocations.WeldmentProfiles] = [@"C:\SW\lang\weldment profiles", paths.WeldmentProfiles],
        };
        var plan = FileLocations.Plan(paths, current);
        Assert.True(plan[0].Changes);
        Assert.Equal(paths.DesignLibrary, plan[0].After[^1]);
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
