using Microsoft.Extensions.Configuration;
using FinSight.SharedKernel.Configuration;
using FinSight.UnitTests.Support;

namespace FinSight.UnitTests.Configuration;

public class DotEnvTests
{
    [Fact]
    public void Parse_commentsBlankLinesAndPairs_returnsValues()
    {
        const string content = "# yorum\n! da yorum\n\nJWT_SECRET=abc==\nDB_URL=jdbc:postgresql://h:5432/x?a=b\nEMPTY=\n  SPACED  =  value  \n";

        var map = DotEnvFile.Parse(content);

        map["JWT_SECRET"].Should().Be("abc==");
        map["DB_URL"].Should().Be("jdbc:postgresql://h:5432/x?a=b");   // ilk '=' ayırıcı, değer içindekiler korunur
        map["EMPTY"].Should().BeEmpty();
        map["SPACED"].Should().Be("value  ");   // Properties.load: baştaki boşluk atlanır, değerin SONUNDAKİ boşluk korunur (K9#4)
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

    // ---------- java.util.Properties.load semantiği (Opus K9#4) ----------

    [Theory]
    [InlineData("A=1", "1")]
    [InlineData("A:1", "1")]
    [InlineData("A 1", "1")]
    [InlineData("A\t1", "1")]
    [InlineData("A = 1", "1")]
    [InlineData("A : 1", "1")]
    [InlineData("A   =   1", "1")]
    [InlineData("A\f1", "1")]
    [InlineData("A=  1", "1")]
    public void Parse_separatorIsEqualsColonOrWhitespace_andSpacesAroundItAreSkipped(string line, string expected)
    {
        var map = DotEnvFile.Parse(line);

        map["A"].Should().Be(expected);
    }

    [Fact]
    public void Parse_onlyTheFirstSeparatorCounts_andLeadingWhitespaceBeforeKeyIsSkipped()
    {
        var map = DotEnvFile.Parse("   \t K1 = a=b:c\nK2:x:y\nK3 : = z\n");

        map["K1"].Should().Be("a=b:c");
        map["K2"].Should().Be("x:y");
        map["K3"].Should().Be("= z");   // boşluk + ':' ayırıcıdan sonra gelen '=' değerdir
    }

    [Fact]
    public void Parse_keyWithoutSeparator_hasEmptyValue_andEmptyKeyIsKept()
    {
        var map = DotEnvFile.Parse("ALONE\n=v\n");

        map["ALONE"].Should().BeEmpty();
        map[""].Should().Be("v");
    }

    [Fact]
    public void Parse_trailingWhitespaceInValueIsPreserved()
    {
        DotEnvFile.Parse("A=x \t \nB=\\ \n")["A"].Should().Be("x \t ");
    }

    [Fact]
    public void Parse_escapes_tnrfAndUnicodeAreConverted_otherBackslashesAreDropped()
    {
        var map = DotEnvFile.Parse("A=a\\tb\\nc\\rd\\fe\nB=\\u0041\\u00e7\\u20AC\nC=x\\qy\\\\z\\=\\:\nD=\\ lead\n");

        map["A"].Should().Be("a\tb\nc\rd\fe");
        map["B"].Should().Be("A\u00e7\u20AC");
        map["C"].Should().Be("xqy\\z=:");   // \q -> q, \\ -> \, \= -> =, \: -> :
        map["D"].Should().Be(" lead");
    }

    [Fact]
    public void Parse_escapedSeparatorInKey_isPartOfTheKey()
    {
        var map = DotEnvFile.Parse("a\\=b\\:c\\ d=value\n");

        map["a=b:c d"].Should().Be("value");
    }

    [Theory]
    [InlineData("A=\\u12")]
    [InlineData("A=\\uZZZZ")]
    public void Parse_malformedUnicodeEscape_throwsLikeJava(string content)
    {
        var act = () => DotEnvFile.Parse(content);

        act.Should().Throw<SettingsException>().Which.Message.Should().Contain("\\uxxxx");
    }

    [Fact]
    public void Parse_backslashAtEndOfLine_continuesAndSkipsLeadingWhitespaceOfTheNextLine()
    {
        var map = DotEnvFile.Parse("A=one \\\n    two \\\n\t three\nB=x\n");

        map["A"].Should().Be("one two three");
        map["B"].Should().Be("x");
    }

    [Fact]
    public void Parse_evenBackslashesAtEndOfLine_doNotContinue()
    {
        var map = DotEnvFile.Parse("A=a\\\\\nB=b\n");

        map["A"].Should().Be("a\\");
        map["B"].Should().Be("b");
    }

    [Fact]
    public void Parse_continuationLineStartingWithHashIsValue_notAComment_andCommentsNeverContinue()
    {
        var map = DotEnvFile.Parse("A=x\\\n# not a comment\n# real comment \\\nB=y\n");

        map["A"].Should().Be("x# not a comment");
        map["B"].Should().Be("y");   // yorum satırındaki '\' sonraki satırı yutmaz
        map.Should().HaveCount(2);
    }

    [Fact]
    public void Parse_commentMarkersOnlyCountAtTheStartOfALine_andCrOnlyLineEndingsWork()
    {
        var map = DotEnvFile.Parse("  # indented comment\r  ! other\rA=1 # not a comment\rB=#v\r");

        map["A"].Should().Be("1 # not a comment");
        map["B"].Should().Be("#v");
        map.Should().HaveCount(2);
    }

    [Fact]
    public void Parse_trailingBackslashAtEndOfFile_isDropped()
    {
        DotEnvFile.Parse("A=x\\")["A"].Should().Be("x");
    }

    // Bilinçli sapmalar (KARARLAR): docker compose da aynı .env'i okur
    [Fact]
    public void Parse_wrappingQuotesAreStripped_onlyWhenTheyMatchAndWrapTheWholeValue()
    {
        var map = DotEnvFile.Parse("A=\"x y\"\nB='x y'\nC=\"x'\nD=\"x\" y\"\nE=\"\"\nF=\"\nG=\"x\" \n");

        map["A"].Should().Be("x y");
        map["B"].Should().Be("x y");
        map["C"].Should().Be("\"x'");
        map["D"].Should().Be("x\" y");   // baştaki ve sondaki tırnak eşleşiyor: soyulur
        map["E"].Should().BeEmpty();
        map["F"].Should().Be("\"");
        map["G"].Should().Be("\"x\" ");   // sonda boşluk korunduğundan değer tırnakla bitmez: sarılı sayılmaz
    }

    [Fact]
    public void Parse_exportPrefixIsIgnored_butOnlyAsAWholeWord()
    {
        var map = DotEnvFile.Parse("export A=1\nexport\tB : 2\nexport   C = 3\nexportD=4\nexport=5\n");

        map["A"].Should().Be("1");
        map["B"].Should().Be("2");
        map["C"].Should().Be("3");
        map["exportD"].Should().Be("4");
        map["export"].Should().Be("5");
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
