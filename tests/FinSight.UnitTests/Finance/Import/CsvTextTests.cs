using System.Text;
using FinSight.Modules.Finance.Services.Import;

namespace FinSight.UnitTests.Finance.Import;

public class CsvTextTests
{
    static CsvTextTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    [Fact]
    public void Decode_utf8WithBom_stripsTheBom()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("Açıklama;Tutar")).ToArray();

        CsvText.Decode(bytes).Should().Be("Açıklama;Tutar");
    }

    [Fact]
    public void Decode_utf8WithoutBom_readsTurkishLetters()
    {
        CsvText.Decode(Encoding.UTF8.GetBytes("İşlem Tarihi;Şükrü Ğ")).Should().Be("İşlem Tarihi;Şükrü Ğ");
    }

    [Fact]
    public void Decode_utf16LittleEndianWithBom_isDecoded()
    {
        var bytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("Açıklama;Tutar")).ToArray();

        CsvText.Decode(bytes).Should().Be("Açıklama;Tutar");
    }

    [Fact]
    public void Decode_utf16BigEndianWithBom_isDecoded()
    {
        var bytes = Encoding.BigEndianUnicode.GetPreamble().Concat(Encoding.BigEndianUnicode.GetBytes("Gıda;Ücret")).ToArray();

        CsvText.Decode(bytes).Should().Be("Gıda;Ücret");
    }

    [Fact]
    public void Decode_windows1254Bytes_fallBackToTurkishCodePage()
    {
        var bytes = Encoding.GetEncoding(1254).GetBytes("Açıklama;İşlem Tarihi;Ğüşöç");

        CsvText.Decode(bytes).Should().Be("Açıklama;İşlem Tarihi;Ğüşöç");
    }

    [Fact]
    public void Decode_plainAscii_isUnchanged()
    {
        CsvText.Decode("date,amount\n"u8.ToArray()).Should().Be("date,amount\n");
    }
}
