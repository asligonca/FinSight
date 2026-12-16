using System.IO.Compression;
using System.Text;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.Modules.Finance.Services.Import;

namespace FinSight.UnitTests.Finance.Import;

public class ExcelFileTests
{
    private static readonly DateOnly Today = new(2026, 12, 16);

    private static byte[] Fixture(string name)
    {
        using var stream = typeof(ExcelFileTests).Assembly.GetManifestResourceStream("Fixtures." + name)!;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>A minimal .xlsx: text as inline strings, numbers as numbers, dates as serial numbers with a date format.</summary>
    private static byte[] Xlsx(params object?[][] rows)
    {
        var sheet = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
        for (var r = 0; r < rows.Length; r++)
        {
            sheet.Append($"<row r=\"{r + 1}\">");
            for (var c = 0; c < rows[r].Length; c++)
            {
                var reference = $"{(char)('A' + c)}{r + 1}";
                switch (rows[r][c])
                {
                    case null:
                        break;
                    case DateOnly date:
                        var serial = date.DayNumber - new DateOnly(1899, 12, 30).DayNumber;
                        sheet.Append($"<c r=\"{reference}\" s=\"1\"><v>{serial}</v></c>");
                        break;
                    case decimal number:
                        sheet.Append($"<c r=\"{reference}\"><v>{number.ToString(System.Globalization.CultureInfo.InvariantCulture)}</v></c>");
                        break;
                    case var text:
                        sheet.Append($"<c r=\"{reference}\" t=\"inlineStr\"><is><t>{System.Security.SecurityElement.Escape(text.ToString())}</t></is></c>");
                        break;
                }
            }
            sheet.Append("</row>");
        }
        sheet.Append("</sheetData></worksheet>");

        var files = new Dictionary<string, string>
        {
            ["[Content_Types].xml"] = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>",
            ["_rels/.rels"] = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>",
            ["xl/workbook.xml"] = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"Hesap hareketleri\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>",
            ["xl/_rels/workbook.xml.rels"] = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>",
            ["xl/styles.xml"] = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><cellXfs count=\"2\"><xf numFmtId=\"0\"/><xf numFmtId=\"14\" applyNumberFormat=\"1\"/></cellXfs></styleSheet>",
            ["xl/worksheets/sheet1.xml"] = sheet.ToString(),
        };
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var entry = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                entry.Write(content);
            }
        }
        return buffer.ToArray();
    }

    private static List<(DateOnly? Date, decimal? Amount, CategoryType? Type, string? Description)> Parse(byte[] content)
    {
        var file = ImportFileReader.Read(content);
        return file.Rows.Select(r => ImportRowParser.Parse(r, file.Columns, Today)).Select(r => (r.OccurredOn, r.Amount, r.Type, r.Description)).ToList();
    }

    private static string FileError(byte[] content)
    {
        var act = () => ImportFileReader.Read(content);
        return act.Should().Throw<TransactionValidationException>().Which.Errors["file"].Single();
    }

    [Fact]
    public void Read_xlsxWithTitleAboveTheTable_findsTheHeaderAndReadsDatesAndNumbers()
    {
        var content = Xlsx(
            ["Örnek Banka - Hesap Hareketleri"],
            [],
            ["Tarih", "Tutar", "Bakiye", "Açıklama"],
            [new DateOnly(2026, 12, 16), -1624.65m, 18087.02m, "Balkan Yerleşkesi"],
            [new DateOnly(2026, 12, 14), 25000m, 43087.02m, "Maaş Ödemesi"]);

        Parse(content).Should().Equal(
            (new DateOnly(2026, 12, 16), 1624.65m, CategoryType.EXPENSE, "Balkan Yerleşkesi"),
            (new DateOnly(2026, 12, 14), 25000m, CategoryType.INCOME, "Maaş Ödemesi"));
    }

    [Fact]
    public void Read_xlsxWithTextCells_parsesThemLikeCsv()
    {
        var content = Xlsx(
            ["Tarih", "Tutar", "Açıklama"],
            ["16.12.2026", "-1.624,65 TL", "Market"]);

        Parse(content).Should().Equal((new DateOnly(2026, 12, 16), 1624.65m, CategoryType.EXPENSE, "Market"));
    }

    [Fact]
    public void Read_xlsxWithBrokenTurkishText_repairsIt()
    {
        var content = Xlsx(
            ["Tarih", "Tutar", "AÃ§Ä±klama"],
            [new DateOnly(2026, 12, 16), -150m, "MerÄ±clÄ± PÄ±lavcÄ±m"]);

        Parse(content).Single().Description.Should().Be("Merıclı Pılavcım");
    }

    [Fact]
    public void Read_oldXlsFile_isRead()
    {
        Parse(Fixture("hesap-hareketleri.xls")).Should().Equal(
            (new DateOnly(2026, 12, 16), 1624.65m, CategoryType.EXPENSE, "Balkan Yerleşkesi"),
            (new DateOnly(2026, 12, 14), 25000m, CategoryType.INCOME, "Maaş Ödemesi"));
    }

    [Fact]
    public void Read_xlsxWithoutDateAndAmountColumns_saysWhichColumnsAreNeeded()
    {
        FileError(Xlsx(["Açıklama", "Not"], ["Market", "x"])).Should().Be("Required columns: date, amount");
    }

    [Fact]
    public void Read_brokenExcelFile_isUnreadable()
    {
        FileError("PK\u0003\u0004 not a zip"u8.ToArray()).Should().Be("File could not be read as Excel");
    }

    [Theory]
    [InlineData("AÃ§Ä±klama", "Açıklama")]
    [InlineData("Açıklama", "Açıklama")]
    [InlineData("Ã", "Ã")]
    public void RepairMojibake_onlyChangesTextThatDecodes(string text, string expected)
    {
        ExcelFile.RepairMojibake(text).Should().Be(expected);
    }
}
