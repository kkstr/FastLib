using FastenerStudio.Core.Macros;

namespace FastenerStudio.Core.Tests;

public class NativeMacroTests
{
    private static readonly MacroEntry Entry = new("id", "Name", "Group", "Summary", "Notes", "https://example.com", null, []);

    private static readonly NativeMacro Macro = new(Entry,
    [
        new MacroSetting("Hide", "flag", "True", "", []),
        new MacroSetting("Step", "number", "1", "", []),
        new MacroSetting("Unit", "choice", "mm", "", ["mm", "cm"]),
        new MacroSetting("Folder", "text", "", "", []),
    ]);

    private static (IReadOnlyDictionary<string, string>? Values, IReadOnlyList<string> Problems) Set(string name, string value) =>
        Macro.Resolve(new Dictionary<string, string> { [name] = value });

    [Fact]
    public void ASettingLeftOutKeepsTheMacrosOwnValue()
    {
        var (values, problems) = Macro.Resolve(new Dictionary<string, string> { ["Unit"] = "cm" });

        Assert.Empty(problems);
        Assert.Equal("cm", values!["Unit"]);
        Assert.Equal("True", values["Hide"]);
        Assert.Equal("1", values["Step"]);
    }

    [Fact]
    public void NothingGivenIsTheMacrosOwnValues()
    {
        var (values, problems) = Macro.Resolve(null);

        Assert.Empty(problems);
        Assert.Equal(4, values!.Count);
    }

    [Theory]
    [InlineData("Hide", "yes")]
    [InlineData("Hide", "true")]
    [InlineData("Step", "ten")]
    [InlineData("Step", "NaN")]
    [InlineData("Unit", "furlong")]
    [InlineData("Folder", "one\r\ntwo")]
    [InlineData("Nothing", "1")]
    public void AWrongValueIsRefusedAndNothingIsResolved(string name, string value)
    {
        var (values, problems) = Set(name, value);

        Assert.Null(values);
        Assert.Single(problems);
    }

    [Fact]
    public void ANumberIsKeptInTheInvariantFormat()
    {
        var (values, _) = Set("Step", "2.50");

        Assert.Equal("2.5", values!["Step"]);
    }

    [Fact]
    public void ATextTooLongIsRefused()
    {
        Assert.Null(Set("Folder", new string('x', NativeMacro.MaxText + 1)).Values);
    }
}
