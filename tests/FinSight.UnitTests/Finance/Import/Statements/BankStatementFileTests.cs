using FinSight.Modules.Finance.Exceptions;
using FinSight.Modules.Finance.Services.Import;
using FinSight.Modules.Finance.Services.Import.Statements;

namespace FinSight.UnitTests.Finance.Import.Statements;

public class BankStatementFileTests
{
    private static string FileError(byte[] content)
    {
        var act = () => ImportFileReader.Read(content);
        return act.Should().Throw<TransactionValidationException>().Which.Errors["file"].Single();
    }

    private static EbcdicStatementPdf AxessLike() => new EbcdicStatementPdf()
        .Text(400, 800, "Hesap Özeti")
        .Text(42, 760, "Kart Numarası")
        .Text(194, 760, "5209 32** **** 9550")
        .Text(56, 700, "İşlem Tarihi")
        .Text(130, 700, "Dönem İçi İşlemler")
        .Text(410, 700, "Borç Tutarı (TL)")
        .Text(56, 680, "24/10/2026")
        .Text(130, 680, "Akbank Mobil-Ödemeniz için teşekkürler")
        .Text(430, 679, "2,646.65(-)")
        .Text(56, 660, "13/11/2026")
        .Text(130, 660, "MİGROS ŞİŞLİ ŞUBE")
        .Text(430, 659, "1,260.55")
        .Text(56, 640, "06/11/2026")
        .Text(130, 640, "Üyelik Ücreti İptali")
        .Text(430, 639, "918.50(-)")
        .Text(43, 40, "Akbank T.A.Ş / www.axess.com.tr");

    [Fact]
    public void Extract_ebcdicBitmapFonts_readsTurkishText()
    {
        var text = PdfStatementTextExtractor.Extract(AxessLike().Build())!;

        text.Lines.Select(l => l.Text).Should().Contain([
            "İşlem Tarihi Dönem İçi İşlemler Borç Tutarı (TL)",
            "24/10/2026 Akbank Mobil-Ödemeniz için teşekkürler 2,646.65(-)",
            "13/11/2026 MİGROS ŞİŞLİ ŞUBE 1,260.55",
        ]);
    }

    [Fact]
    public void Read_axessPdf_becomesImportRows()
    {
        var file = ImportFileReader.Read(AxessLike().Build());

        file.Columns.Should().Be(new ImportColumns(0, 1, 2, null, null));
        file.Bank.Should().Be("Akbank Axess");
        file.CardLastFour.Should().Be("9550");
        file.Rows.Select(r => (r.Line, string.Join("|", r.Cells))).Should().Equal(
            (1, "2026-11-13|-1260.55|MİGROS ŞİŞLİ ŞUBE"),
            (2, "2026-11-06|918.50|Üyelik Ücreti İptali"));
    }

    [Fact]
    public void Read_axessPdfWithStandardFonts_becomesImportRows()
    {
        var pdf = StandardStatementPdf.Build(
            (56, 700, "Axess Hesap Ozetiniz"),
            (56, 680, "13/11/2026"),
            (104, 680, "MIGROS"),
            (430, 680, "45.90"));

        ImportFileReader.Read(pdf).Rows.Should().ContainSingle().Which.Cells.Should().Equal("2026-11-13", "-45.90", "MIGROS");
    }

    [Fact]
    public void Read_otherBank_usesTheGenericReader()
    {
        var file = ImportFileReader.Read(StandardStatementPdf.Build(
            (56, 720, "Baska Banka Kredi Karti Hesap Ozeti"),
            (56, 700, "Kart No 4282 20** **** 1234"),
            (56, 680, "13.11.2026"), (130, 680, "MIGROS"), (430, 680, "1.260,55"),
            (56, 660, "Toplam"), (430, 660, "1.260,55")));

        file.Bank.Should().Be("GENERIC");
        file.CardLastFour.Should().Be("1234");
        file.Rows.Should().ContainSingle().Which.Cells.Should().Equal("2026-11-13", "-1260.55", "MIGROS");
    }

    [Fact]
    public void Read_pdfWithoutText_saysSo()
    {
        FileError(StandardStatementPdf.Build()).Should().Be("The PDF has no readable text");
    }

    [Theory]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 })]
    public void Read_photo_isNotSupported(byte[] content)
    {
        FileError(content).Should().Be("Photos are not supported; upload a PDF, Excel or CSV file");
    }

    [Fact]
    public void Read_statementWithoutSpending_hasNoTransactions()
    {
        FileError(StandardStatementPdf.Build((56, 700, "Axess"), (56, 680, "Genel Toplam"), (430, 680, "0.00")))
            .Should().Be("No transactions were found in the statement");
    }

    [Fact]
    public void Read_brokenPdf_isUnreadable()
    {
        FileError("%PDF-1.7\nnot really a pdf"u8.ToArray()).Should().Be("File could not be read as PDF");
    }

    [Fact]
    public void Read_pdfOverFiveMegabytes_isRejected()
    {
        var content = new byte[5 * 1024 * 1024 + 1];
        "%PDF-"u8.CopyTo(content);

        FileError(content).Should().Be("PDF must be at most 5 MB");
    }
}
