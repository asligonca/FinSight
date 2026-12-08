using System.Text;
using FinSight.SharedKernel.Migrations;

namespace FinSight.UnitTests.Migrations;

// Flyway ChecksumCalculator: satırlar readLine ile ayrılır, BOM atılır, satır sonu hariç UTF-8 baytları CRC32'lenir.
// Beklenen değerler algoritmadan BAĞIMSIZ üretildi (Python zlib.crc32 ile aynı kural), C# CRC tablosundan değil.
public class FlywayChecksumTests
{
    private static int Of(string text) => FlywayChecksum.Compute(Encoding.UTF8.GetBytes(text));

    [Fact]
    public void Compute_emptyContent_isZero()
    {
        FlywayChecksum.Compute([]).Should().Be(0);
    }

    [Fact]
    public void Compute_knownVector_matchesIndependentCrc32()
    {
        // crc32("SELECT 1;") = 78787420
        Of("SELECT 1;").Should().Be(78787420);
    }

    [Fact]
    public void Compute_lineEndings_doNotAffectChecksum()
    {
        var lf = Of("a\nb\n");
        var crlf = Of("a\r\nb\r\n");
        var cr = Of("a\rb\r");

        lf.Should().Be(-1635563411);
        crlf.Should().Be(lf);
        cr.Should().Be(lf);
    }

    [Fact]
    public void Compute_trailingNewline_doesNotAffectChecksum()
    {
        // Satır sonları çıkarıldığı için "a\nb" ve "a\nb\n" aynı: Flyway'de de böyle
        Of("a\nb").Should().Be(Of("a\nb\n"));
    }

    [Fact]
    public void Compute_blankLines_doNotAffectChecksumBecauseTheyContributeNoBytes()
    {
        Of("a\n\n\nb").Should().Be(Of("a\nb"));
    }

    [Fact]
    public void Compute_byteOrderMark_isStripped()
    {
        var withBom = FlywayChecksum.Compute([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("SELECT 1;")]);

        withBom.Should().Be(78787420);
    }

    [Fact]
    public void Compute_byteOrderMarkInsideLaterLine_isNotStripped()
    {
        // Flyway yalnızca ilk satırın başındaki BOM'u atar
        Of("a\n﻿b").Should().NotBe(Of("a\nb"));
    }

    [Fact]
    public void Compute_contentChange_changesChecksum()
    {
        Of("SELECT 1;").Should().NotBe(Of("SELECT 2;"));
        Of("a b").Should().NotBe(Of("a  b"));
    }

    [Fact]
    public void Compute_nonAsciiContent_usesUtf8Bytes()
    {
        // crc32("giriş adresi".encode("utf-8")) bağımsız hesaplandı
        Of("giriş adresi").Should().Be(-1716367820);
    }

    [Fact]
    public void Compute_invalidUtf8_isReplacedLikeJavaReader()
    {
        // Java InputStreamReader geçersiz baytı U+FFFD yapar: EF BF BD olarak CRC'lenir
        FlywayChecksum.Compute([0xFF]).Should().Be(Of("�"));
    }

    [Theory]
    [InlineData("V1__create_users.sql", 1446329963)]
    [InlineData("V2__create_user_identities.sql", -758880030)]
    [InlineData("V3__create_email_verification_tokens.sql", 468865465)]
    [InlineData("V4__add_pending_email_to_users.sql", -577843448)]
    [InlineData("V5__create_refresh_tokens.sql", 785918110)]
    public void Compute_embeddedJavaMigrations_matchIndependentlyComputedFlywayChecksums(string file, int expected)
    {
        var script = MigrationScript.LoadEmbedded(typeof(FinSight.Api.Startup.StartupDatabase).Assembly).Single(s => s.Script == file);

        script.Checksum.Should().Be(expected);
    }
}
