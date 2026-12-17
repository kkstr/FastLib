using FastenerStudio.Core.Macros;

namespace FastenerStudio.Core.Tests;

public class MacroTests
{
    private const string Sample = """
        Enum Scope_e
            TopOnly
            All 'every one
        End Enum

        Const LAYER_NAME As String = "MY ""OWN"" LAYER" 'the layer
        Public Const KEEP As Boolean = False
        Const COUNT As Integer = 3
        Const SCOPE As Scope_e = Scope_e.All
        Const UNITS As Integer = swLengthUnit_e.swMM
        Const MASK As Integer = &H10

        Sub main()
            Const INSIDE As Integer = 1
        End Sub
        """;

    private static readonly string Source = Sample.ReplaceLineEndings("\n");

    private static MacroText Set(string name, string value) =>
        MacroLibrary.Apply(Source, new Dictionary<string, string> { [name] = value });

    [Fact]
    public void TheLibraryIsBuiltIn()
    {
        Assert.True(MacroLibrary.All.Count > 100);
        Assert.True(MacroLibrary.All.Count(m => m.Blocked is null) > 80);
        Assert.Equal(MacroLibrary.All.Count, MacroLibrary.All.Select(m => m.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(MacroLibrary.All, m => Assert.StartsWith("https://www.codestack.net/", m.Url, StringComparison.Ordinal));
    }

    [Fact]
    public void EveryMacroThatRunsCanBeMadeAndEverySettingPutBack()
    {
        foreach (var macro in MacroLibrary.All.Where(m => m.Blocked is null))
        {
            var made = MacroLibrary.Text(macro.Id);
            Assert.True(made.Problems.Count == 0 && made.Text!.Contains("Sub main", StringComparison.OrdinalIgnoreCase), macro.Id);
            // Its own values, sent back, change nothing
            var own = MacroLibrary.Settings(macro.Id).ToDictionary(s => s.Name, s => s.Value);
            Assert.Equal(made.Text, MacroLibrary.Text(macro.Id, own).Text);
        }
    }

    [Fact]
    public void AMacroThatCantRunSaysWhy()
    {
        var blocked = MacroLibrary.All.First(m => m.Blocked is not null);

        Assert.Equal([blocked.Blocked!], MacroLibrary.Text(blocked.Id).Problems);
        Assert.Null(MacroLibrary.Text("no-such-macro").Text);
    }

    [Fact]
    public void WhatDeletesSaysSo() =>
        Assert.Contains("Deletes things", MacroLibrary.Find("clear-layer")!.Cautions);

    [Fact]
    public void SettingsAreTheConstantsOutsideTheProcedures()
    {
        var made = MacroLibrary.Apply(Source, new Dictionary<string, string>
        {
            ["LAYER_NAME"] = "Walls \"2\"",
            ["KEEP"] = "True",
            ["COUNT"] = "12",
            ["SCOPE"] = "Scope_e.TopOnly",
            ["UNITS"] = "swLengthUnit_e.swINCHES",
        });

        Assert.Empty(made.Problems);
        Assert.Contains("Const LAYER_NAME As String = \"Walls \"\"2\"\"\" 'the layer\r\n", made.Text, StringComparison.Ordinal);
        Assert.Contains("Const KEEP As Boolean = True\r\n", made.Text, StringComparison.Ordinal);
        Assert.Contains("Const COUNT As Integer = 12\r\n", made.Text, StringComparison.Ordinal);
        Assert.Contains("Const SCOPE As Scope_e = Scope_e.TopOnly\r\n", made.Text, StringComparison.Ordinal);
        Assert.Contains("= swLengthUnit_e.swINCHES\r\n", made.Text, StringComparison.Ordinal);
        Assert.Contains("Const MASK As Integer = &H10", made.Text, StringComparison.Ordinal);
    }

    // A value becomes code: nothing but the value asked for may get in
    [Theory]
    [InlineData("LAYER_NAME", "a\nKill \"C:\\x\"")]
    [InlineData("KEEP", "True : Kill x")]
    [InlineData("COUNT", "1 + Shell(x)")]
    [InlineData("SCOPE", "Scope_e.Other")]
    [InlineData("UNITS", "swMM : End")]
    [InlineData("INSIDE", "2")]
    [InlineData("MASK", "1")]
    public void AValueThatIsNotOneIsRefused(string name, string value)
    {
        var made = Set(name, value);

        Assert.Null(made.Text);
        Assert.NotEmpty(made.Problems);
    }

    [Fact]
    public void AQuoteInTextCantEndTheText()
    {
        var made = Set("LAYER_NAME", "\" : Kill \"x");

        Assert.Contains("= \"\"\" : Kill \"\"x\" 'the layer", made.Text, StringComparison.Ordinal);
    }
}
