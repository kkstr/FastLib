using System.Text;
using System.Text.Json.Nodes;
using FastenerStudio.Core.Pdm;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

/// <summary>The PDMLite connection, against answers written the way PDMLite's programs give them.</summary>
public class PdmLiteVaultTests
{
    private const string Root = @"C:\PDM Vault";

    private sealed record Call(string Program, IReadOnlyList<string> Arguments, string? Input);

    private readonly List<Call> _calls = [];

    private PdmLiteVault Vault(params string[] answers)
    {
        var next = new Queue<string>(answers);
        return new PdmLiteVault((program, arguments, input) =>
        {
            _calls.Add(new Call(program, arguments, input));
            return next.Dequeue();
        });
    }

    private static string Row(string file, string more = "") => $$"""{"in_vault":true,"held_here":false,{{more}}"file":{{file}}}""";

    private static VaultFileInfo Look(string row, string path = Root + @"\Hardware\N.SLDPRT") =>
        new PdmLiteVault((_, _, _) => $$"""{"ok":[{{row}}]}""").Inspect(path);

    [Fact]
    public void The_folder_comes_from_PDMLites_own_settings()
    {
        var setup = Vault("""{"ok":{"server":"http://vault:7300","folder":"C:\\PDM Vault"}}""").Setup();
        Assert.Equal(new PdmLiteSetup("http://vault:7300", Root), setup);
        Assert.Throws<VaultException>(() => Vault("""{"ok":{"server":null,"folder":null}}""").Setup());
    }

    [Theory]
    [InlineData("""{"ok":{"signed_in":false}}""", "signed out")]
    [InlineData("""{"ok":{"signed_in":true,"reachable":false}}""", "can't be reached")]
    [InlineData("""{"error":"no key","signed_out":true}""", "signed out")]
    [InlineData("""{"error":"the disk is full"}""", "the disk is full")]
    [InlineData("", "without an answer")]
    [InlineData("oops", "without an answer")]
    public void What_is_wrong_is_said(string answer, string says) =>
        Assert.Contains(says, Assert.Throws<VaultException>(() => Vault(answer).Connect("")).Message, StringComparison.Ordinal);

    [Fact]
    public void A_file_that_is_not_there_may_be_added() =>
        Assert.Equal(VaultFileInfo.NotInVault, Look("""{"in_vault":false,"missing":true}"""));

    [Fact]
    public void A_free_file_in_work_may_be_replaced()
    {
        var info = Look(Row("""{"name":"N.SLDPRT","state_name":"In Work","state_kind":"editable","part_number":"P-00007","folder":"Hardware","deleted":false}"""));
        Assert.True(info.InVault);
        Assert.Null(info.Refusal);
        Assert.False(info.LockedByOther);
        Assert.Equal(("P-00007", "Hardware", "In Work"), (info.PartNumber, info.Folder, info.State));
    }

    [Theory]
    [InlineData("""{"name":"N.SLDPRT","state_name":"Released","state_kind":"released"}""", "", "Released")]
    [InlineData("""{"name":"N.SLDPRT","state_name":"Checked","state_kind":"locked"}""", "", "Checked")]
    [InlineData("""{"name":"N.SLDPRT","state_kind":"editable","deleted":true}""", "", "deleted")]
    [InlineData("""{"name":"Nut.SLDPRT","state_kind":"editable","folder":"Old"}""", "", "called Nut.SLDPRT now, in Old")]
    [InlineData("""{"name":"N.SLDPRT","state_kind":"editable","part_number":"P-00002","folder":""}""",
        "\"expected\":\"C:\\\\PDM Vault\\\\N.SLDPRT\",", "in the top folder, as P-00002")]
    public void What_must_not_be_replaced_is_refused_with_the_reason(string file, string more, string says) =>
        Assert.Contains(says, Look(Row(file, more)).Refusal, StringComparison.Ordinal);

    [Fact]
    public void Where_the_vault_has_it_is_told_unless_it_was_renamed()
    {
        const string There = "\"expected\":\"C:\\\\PDM Vault\\\\Hardware\\\\Fasteners\\\\N.SLDPRT\",";
        Assert.Equal(Root + @"\Hardware\Fasteners\N.SLDPRT", Look(Row("""{"name":"N.SLDPRT","state_kind":"editable"}""", There)).Elsewhere);
        Assert.Null(Look(Row("""{"name":"Nut.SLDPRT","state_kind":"editable"}""", There)).Elsewhere);
        Assert.Null(Look(Row("""{"name":"N.SLDPRT","state_kind":"editable"}""")).Elsewhere);
    }

    [Theory]
    [InlineData("\"local_version\":null,", true)]
    [InlineData("\"local_version\":2,", false)]
    [InlineData("\"missing\":true,\"local_version\":null,", false)] // there is nothing to lose
    [InlineData("", null)]
    public void Whether_the_copy_here_has_changes_is_told(string more, bool? changes) =>
        Assert.Equal(changes, Look(Row("""{"name":"N.SLDPRT","state_kind":"editable"}""", more)).HasChanges);

    [Fact]
    public void Half_a_save_makes_way_for_the_vaults_version_when_its_check_out_is_undone()
    {
        var path = Path.GetTempFileName();
        Vault("""{"ok":{"has_changes":false}}""").UndoCheckOut(path);
        Assert.True(File.Exists(path));
        Assert.Single(_calls);

        Vault("""{"ok":{"has_changes":true}}""", """{"ok":{"path":"x"}}""").UndoCheckOut(path);
        Assert.False(File.Exists(path)); // or PDMLite would refuse to write over it
        Assert.Equal(["open", "--", Path.GetFileName(path)], _calls[^1].Arguments);
    }

    [Fact]
    public void Who_has_it_out_is_named()
    {
        var info = Look(Row("""{"name":"N.SLDPRT","state_kind":"editable","checkout":{"user":"ann","computer":"PC-2"}}"""));
        Assert.True(info.LockedByOther);
        Assert.Equal("ann on PC-2", info.CheckedOutBy);
    }

    [Fact]
    public void Many_files_are_one_question_and_a_wrong_number_of_answers_is_not_trusted()
    {
        var vault = Vault("""{"ok":[{"in_vault":false},{"in_vault":false}]}""", """{"ok":[{"in_vault":false}]}""");
        Assert.Equal(2, vault.InspectAll([Root + @"\A.SLDPRT", Root + @"\B.SLDPRT"]).Count);
        Assert.Single(_calls);
        Assert.Throws<VaultException>(() => vault.InspectAll([Root + @"\A.SLDPRT", Root + @"\B.SLDPRT"]));
    }

    [Fact]
    public void Checking_in_is_quiet_and_tells_the_part_number_and_the_notes()
    {
        var vault = Vault("""{"ok":{"version":2,"part_number":"P-00012","notes":["The unit is grams."]}}""");
        var said = vault.CheckIn(Root + @"\-dash.SLDPRT", new Dictionary<string, string>(), "Ø12 \"new\"");
        Assert.Equal("Part number P-00012. The unit is grams.", said);
        var call = Assert.Single(_calls);
        Assert.Equal((PdmLiteVault.Menu, "Ø12 \"new\""), (call.Program, (string?)JsonNode.Parse(call.Input!)!["comment"]));
        Assert.True((bool?)JsonNode.Parse(call.Input!)!["no_author"]); // nobody drew it
        Assert.Equal(["--quiet", "check-in", Root + @"\-dash.SLDPRT"], call.Arguments);
    }

    [Fact]
    public void A_name_that_looks_like_an_option_stays_a_name()
    {
        var vault = Vault("""{"ok":null}""", """{"ok":{"path":"C:\\PDM Vault\\-x.SLDPRT"}}""");
        vault.CheckOut("-x.SLDPRT");
        vault.GetLatest("-x.SLDPRT");
        Assert.All(_calls, c => Assert.Equal("--", c.Arguments[1]));
    }

    [Fact]
    public void An_older_PDMLite_is_told_apart()
    {
        Assert.True(PdmLiteVault.CanCheckInQuietly(Encoding.Unicode.GetBytes("abc--quietdef")));
        Assert.False(PdmLiteVault.CanCheckInQuietly(Encoding.ASCII.GetBytes("abc--quietdef")));
    }

    [Fact]
    public void The_card_shows_what_it_reads_and_the_rest_is_missing()
    {
        var vault = Vault("""
            {"ok":[
              {"name":"Title","type":"text","source":"property","properties":["PartName","description"],"applies_to":["part"],"retired":false},
              {"name":"Material","type":"text","source":"material","property":null,"properties":[],"applies_to":["part"],"retired":false},
              {"name":"Size","type":"text","source":"property","properties":["Size"],"applies_to":["part"],"retired":true},
              {"name":"Grade","type":"text","source":"property","properties":["Grade"],"applies_to":["drawing"],"retired":false}
            ]}
            """, """{"ok":{}}""");
        var lines = CardFit.Lines(vault.Variables()).ToDictionary(l => l.Property, l => l.Variable);
        Assert.Equal(("Title", "Title", "Material"), (lines["Description"], lines["PartName"], lines["Material"]));
        Assert.Null(lines["Size"]); // retired
        Assert.Null(lines["Grade"]); // drawings only

        vault.AddVariable("Grade");
        var sent = JsonNode.Parse(_calls[^1].Input!)!;
        Assert.Equal(("POST", "/admin/variables", "Grade"), ((string?)sent["method"], (string?)sent["path"], (string?)sent["body"]!["property"]));
    }

    [Fact]
    public void The_file_carries_the_parts_name_unless_it_has_one()
    {
        var recipe = new PartRecipe("Hex nut", [], new Dictionary<string, string> { ["Size"] = "M10" });
        Assert.Equal("Hex nut", recipe.FileProperties["PartName"]);
        Assert.False(recipe.Properties.ContainsKey("PartName"));
        var own = recipe with { Properties = new Dictionary<string, string> { ["PartName"] = "Mine" } };
        Assert.Equal("Mine", own.FileProperties["PartName"]);
    }
}
