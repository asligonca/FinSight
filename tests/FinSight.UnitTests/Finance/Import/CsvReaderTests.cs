using FinSight.Modules.Finance.Services.Import;

namespace FinSight.UnitTests.Finance.Import;

public class CsvReaderTests
{
    private static List<string[]> Cells(string text)
        => CsvReader.Parse(text).Records.Select(r => r.Cells.ToArray()).ToList();

    [Fact]
    public void Parse_semicolonHeader_usesSemicolon()
    {
        var (delimiter, records) = CsvReader.Parse("Tarih;Tutar\n13.12.2026;10,50\n");

        delimiter.Should().Be(';');
        records.Should().HaveCount(2);
        records[1].Cells.Should().Equal("13.12.2026", "10,50");
    }

    [Fact]
    public void Parse_commaHeader_usesComma()
    {
        var (delimiter, records) = CsvReader.Parse("date,amount\n2026-12-13,10.50\n");

        delimiter.Should().Be(',');
        records[1].Cells.Should().Equal("2026-12-13", "10.50");
    }

    [Fact]
    public void Parse_tabHeader_usesTab()
    {
        CsvReader.Parse("date\tamount\n2026-12-13\t10\n").Delimiter.Should().Be('\t');
    }

    [Fact]
    public void Parse_tie_prefersSemicolon()
    {
        CsvReader.Parse("a;b,c\n").Delimiter.Should().Be(';');
    }

    [Fact]
    public void Parse_noDelimiterInHeader_defaultsToSemicolon()
    {
        CsvReader.Parse("single\nvalue\n").Delimiter.Should().Be(';');
    }

    [Fact]
    public void Parse_quotedCellWithDelimiter_keepsItInOneCell()
    {
        Cells("a;b\n\"x;y\";z\n")[1].Should().Equal("x;y", "z");
    }

    [Fact]
    public void Parse_quotedCellWithDoubledQuotes_unescapesThem()
    {
        Cells("a;b\n\"he said \"\"hi\"\"\";z\n")[1].Should().Equal("he said \"hi\"", "z");
    }

    [Fact]
    public void Parse_quotedCellWithNewline_keepsItAndCountsLines()
    {
        var (_, records) = CsvReader.Parse("a;b\n\"line1\nline2\";z\nlast;row\n");

        records[1].Cells.Should().Equal("line1\nline2", "z");
        records[1].Line.Should().Be(2);
        records[2].Line.Should().Be(4);
    }

    [Fact]
    public void Parse_crlfAndNoTrailingNewline_areHandled()
    {
        var rows = Cells("a;b\r\n1;2\r\n3;4");

        rows.Should().HaveCount(3);
        rows[2].Should().Equal("3", "4");
    }

    [Fact]
    public void Parse_blankLines_areReturnedAsBlankRecords()
    {
        var (_, records) = CsvReader.Parse("a;b\n\n1;2\n   ;  \n");

        records.Select(r => r.IsBlank).Should().Equal(false, true, false, true);
        records[2].Line.Should().Be(3);
    }

    [Fact]
    public void Parse_emptyText_returnsNoRecords()
    {
        CsvReader.Parse(string.Empty).Records.Should().BeEmpty();
    }

    [Fact]
    public void Parse_emptyTrailingCell_isKept()
    {
        Cells("a;b;c\n1;2;\n")[1].Should().Equal("1", "2", string.Empty);
    }
}
