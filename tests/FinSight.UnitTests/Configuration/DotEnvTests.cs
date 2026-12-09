using Microsoft.Extensions.Configuration;
using FinSight.SharedKernel.Configuration;
using FinSight.UnitTests.Support;

namespace FinSight.UnitTests.Configuration;

public class DotEnvTests
{
    [Fact]
    public void Parse_commentsBlankLinesAndPairs_returnsValues()
    {
        const string content = "# yorum\n\nJWT_SECRET=abc==\nDB_URL=postgresql://h:5432/x?a=b\nEMPTY=\n  SPACED  =  value  \n";

        var map = DotEnvFile.Parse(content);

        map["JWT_SECRET"].Should().Be("abc==");
        map["DB_URL"].Should().Be("postgresql://h:5432/x?a=b");
        map["EMPTY"].Should().BeEmpty();
        map["SPACED"].Should().Be("value");
        map.Should().NotContainKey("# yorum");
    }

    [Fact]
    public void Parse_crlfAndQuotedValuesAndExport_areHandled()
    {
        var map = DotEnvFile.Parse("A=\"quoted value\"\r\nB='single'\r\nexport C=exported\r\nD=\"unterminated\r\n");

        map["A"].Should().Be("quoted value");
        map["B"].Should().Be("single");
        map["C"].Should().Be("exported");
        map["D"].Should().Be("\"unterminated");
    }

    [Fact]
    public void Parse_duplicateKey_lastWins()
    {
        DotEnvFile.Parse("A=1\nA=2\n")["A"].Should().Be("2");
    }

    [Fact]
    public void Find_searchesUpwardFromStartDirectory()
    {
        using var temp = new TempDirectory();
        temp.Write(".env", "X=1");
        Directory.CreateDirectory(Path.Combine(temp.Path, "a", "b", "c"));

        var found = DotEnvFile.Find(Path.Combine(temp.Path, "a", "b", "c"));

        found.Should().Be(Path.Combine(temp.Path, ".env"));
    }

    [Fact]
    public void Find_nearestDotEnvWins()
    {
        using var temp = new TempDirectory();
        temp.Write(".env", "X=outer");
        temp.Write("sub/.env", "X=inner");

        DotEnvFile.Parse(File.ReadAllText(DotEnvFile.Find(Path.Combine(temp.Path, "sub"))!))["X"].Should().Be("inner");
    }

    [Fact]
    public void Find_noFileAnywhereUpwards_returnsNull()
    {
        DotEnvFile.Find(null).Should().BeNull();
        DotEnvFile.Find("").Should().BeNull();
    }

    [Theory]
    [InlineData("A=1", "1")]
    [InlineData("A = 1", "1")]
    [InlineData("  A=1  ", "1")]
    [InlineData("A=a=b", "a=b")]
    [InlineData("A=value # note", "value")]
    [InlineData("A=\"value # kept\"", "value # kept")]
    [InlineData("A='$NOT_EXPANDED'", "$NOT_EXPANDED")]
    [InlineData("A=\"line\\nbreak\"", "line\nbreak")]
    public void Parse_valueForms(string line, string expected)
    {
        DotEnvFile.Parse(line)["A"].Should().Be(expected);
    }

    [Fact]
    public void Parse_linesWithoutEqualsSign_areIgnored()
    {
        var map = DotEnvFile.Parse("JUST_A_WORD\n=no_key\nA=1\n");

        map.Should().ContainSingle().Which.Key.Should().Be("A");
    }

    [Fact]
    public void Parse_exportPrefixIsIgnored_butOnlyAsAWholeWord()
    {
        var map = DotEnvFile.Parse("export A=1\nexport\tB=2\nexportD=4\n");

        map["A"].Should().Be("1");
        map["B"].Should().Be("2");
        map["exportD"].Should().Be("4");
    }

    [Fact]
    public void SettingsReader_environmentOverridesDotEnv()
    {
        var reader = TestSettings.Reader(
            new Dictionary<string, string> { ["A"] = "env" },
            new Dictionary<string, string> { ["A"] = "file", ["B"] = "file-b" });

        reader.Get("A").Should().Be("env");
        reader.Get("B").Should().Be("file-b");
        reader.Get("C").Should().BeNull();
    }

    [Fact]
    public void SettingsReader_fromEnvironment_readsDotEnvFoundUpwards()
    {
        using var temp = new TempDirectory();
        temp.Write(".env", "FINSIGHT_UNIT_TEST_ONLY_KEY=from-file");
        Directory.CreateDirectory(Path.Combine(temp.Path, "deep"));

        var reader = SettingsReader.FromEnvironment(Path.Combine(temp.Path, "deep"));

        reader.Get("FINSIGHT_UNIT_TEST_ONLY_KEY").Should().Be("from-file");
    }

    [Fact]
    public void SettingsReader_fromConfiguration_configurationOverridesDotEnv()
    {
        using var temp = new TempDirectory();
        temp.Write(".env", "K=file\nL=file");
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["K"] = "config" })
            .Build();

        var reader = SettingsReader.FromConfiguration(config, temp.Path);

        reader.Get("K").Should().Be("config");
        reader.Get("L").Should().Be("file");
    }
}
