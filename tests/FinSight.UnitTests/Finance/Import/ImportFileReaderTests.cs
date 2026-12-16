using System.Text;
using FinSight.Modules.Finance.Exceptions;
using FinSight.Modules.Finance.Services.Import;

namespace FinSight.UnitTests.Finance.Import;

public class ImportFileReaderTests
{
    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static string FileError(byte[] content)
    {
        var act = () => ImportFileReader.Read(content);
        return act.Should().Throw<TransactionValidationException>().Which.Errors["file"].Single();
    }

    [Fact]
    public void Read_turkishHeaders_mapsAllColumns()
    {
        var file = ImportFileReader.Read(Bytes("İşlem Tarihi;Açıklama;Tutar;Kategori;Tür\n13.12.2026;Market;-50,00;Market;Gider\n"));

        file.Columns.Should().Be(new ImportColumns(0, 2, 1, 3, 4));
        file.Rows.Should().HaveCount(1);
        file.Rows[0].Line.Should().Be(2);
    }

    [Theory]
    [InlineData("date,amount\n2026-12-13,10\n", 0, 1)]
    [InlineData("Transaction Date,Amount,Detay\n2026-12-13,10,x\n", 0, 1)]
    [InlineData("Miktar;Tarih\n10;13.12.2026\n", 1, 0)]
    [InlineData("islemtarihi;tutartl\n13.12.2026;10\n", 0, 1)]
    public void Read_headerAliases_areRecognised(string csv, int date, int amount)
    {
        var columns = ImportFileReader.Read(Bytes(csv)).Columns;

        columns.Date.Should().Be(date);
        columns.Amount.Should().Be(amount);
    }

    [Fact]
    public void Read_skipsBlankLinesBeforeAndBetweenRows()
    {
        var file = ImportFileReader.Read(Bytes("\n\nTarih;Tutar\n\n13.12.2026;10\n;\n14.12.2026;20\n"));

        file.Rows.Select(r => r.Line).Should().Equal(5, 7);
    }

    [Fact]
    public void Read_emptyContent_requiresFile()
    {
        FileError([]).Should().Be("File is required");
    }

    [Fact]
    public void Read_moreThanOneMegabyte_isRejected()
    {
        FileError(new byte[1024 * 1024 + 1]).Should().Be("File must be at most 1 MB");
    }

    [Fact]
    public void Read_headerOnly_isUnreadable()
    {
        FileError(Bytes("Tarih;Tutar\n")).Should().Be("File could not be read as CSV");
    }

    [Fact]
    public void Read_onlyBlankLines_isUnreadable()
    {
        FileError(Bytes("\n\n  \n")).Should().Be("File could not be read as CSV");
    }

    [Fact]
    public void Read_missingRequiredColumns_isReported()
    {
        FileError(Bytes("Açıklama;Tutar\nx;10\n")).Should().Be("Required columns: date, amount");
        FileError(Bytes("Tarih;Açıklama\n13.12.2026;x\n")).Should().Be("Required columns: date, amount");
    }

    [Fact]
    public void Read_exactlyOneThousandRows_isAccepted()
    {
        var csv = "date;amount\n" + string.Concat(Enumerable.Repeat("2026-01-01;10\n", 1000));

        ImportFileReader.Read(Bytes(csv)).Rows.Should().HaveCount(1000);
    }

    [Fact]
    public void Read_moreThanOneThousandRows_isRejected()
    {
        var csv = "date;amount\n" + string.Concat(Enumerable.Repeat("2026-01-01;10\n", 1001));

        FileError(Bytes(csv)).Should().Be("File can have at most 1000 rows");
    }
}
