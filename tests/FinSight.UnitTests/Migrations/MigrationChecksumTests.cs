using System.Text;
using FinSight.SharedKernel.Migrations;

namespace FinSight.UnitTests.Migrations;

public class MigrationChecksumTests
{
    private static int Of(string text) => MigrationChecksum.Compute(Encoding.UTF8.GetBytes(text));

    [Fact]
    public void Compute_emptyContent_isZero()
    {
        MigrationChecksum.Compute([]).Should().Be(0);
    }

    [Fact]
    public void Compute_knownVector_matchesIndependentCrc32()
    {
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
        var withBom = MigrationChecksum.Compute([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("SELECT 1;")]);

        withBom.Should().Be(78787420);
    }

    [Fact]
    public void Compute_byteOrderMarkInsideLaterLine_isNotStripped()
    {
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
        Of("giriş adresi").Should().Be(-1716367820);
    }

    [Fact]
    public void Compute_invalidUtf8_isReplaced()
    {
        MigrationChecksum.Compute([0xFF]).Should().Be(Of("�"));
    }

    [Theory]
    [InlineData("0001_create_users.sql", 1446329963)]
    [InlineData("0002_create_user_identities.sql", -758880030)]
    [InlineData("0003_create_email_verification_tokens.sql", 468865465)]
    [InlineData("0004_add_pending_email_to_users.sql", 223044794)]
    [InlineData("0005_create_refresh_tokens.sql", 678366803)]
    [InlineData("0006_create_categories.sql", 2107506925)]
    [InlineData("0007_create_transactions.sql", 2132119986)]
    [InlineData("0008_financial_integrity.sql", -2123053629)]
    [InlineData("0009_extend_categories.sql", -341444374)]
    [InlineData("0010_add_transaction_imports.sql", 170487267)]
    public void Compute_embeddedMigrations_matchKnownChecksums(string file, int expected)
    {
        var script = MigrationScript.LoadEmbedded(typeof(FinSight.Api.Startup.StartupDatabase).Assembly).Single(s => s.Script == file);

        script.Checksum.Should().Be(expected);
    }
}
