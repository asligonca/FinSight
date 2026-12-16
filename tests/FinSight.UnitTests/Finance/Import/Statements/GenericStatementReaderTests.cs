using FinSight.Modules.Finance.Services.Import.Statements;

namespace FinSight.UnitTests.Finance.Import.Statements;

public class GenericStatementReaderTests
{
    private readonly GenericStatementReader reader = new();

    private static StatementLine Line(params string[] cells)
        => new(0, cells.Select((c, i) => new StatementCell(i * 100, i * 100 + 50, c)).ToList());

    private static StatementText Statement(string title, params StatementLine[] lines)
        => new(string.Empty, [new StatementPage(1, [Line(title), .. lines])]);

    private static StatementText CardStatement(params StatementLine[] lines) => Statement("Kredi Kartı Hesap Özeti", lines);

    private static StatementText AccountStatement(params StatementLine[] lines) => Statement("Vadesiz Hesap Hareketleri", lines);

    [Fact]
    public void CanRead_anyStatement_isTrue()
    {
        reader.CanRead(Statement("Herhangi Bir Banka")).Should().BeTrue();
        reader.BankName.Should().Be("GENERIC");
    }

    [Fact]
    public void Read_cardStatement_plainAmountsAreSpendingAndMarkedOnesRefunds()
    {
        var rows = reader.Read(CardStatement(
            Line("13.11.2026", "MIGROS ANKARA", "1.260,55"),
            Line("14.11.2026", "IADE - TRENDYOL", "-50,00"),
            Line("15.11.2026", "NETFLIX", "99,99 TL"),
            Line("16.11.2026", "HEDIYE PUAN", "10,00 (+)")));

        rows.Should().Equal(
            new StatementRow(new DateOnly(2026, 11, 13), -1260.55m, "MIGROS ANKARA"),
            new StatementRow(new DateOnly(2026, 11, 14), 50.00m, "IADE - TRENDYOL"),
            new StatementRow(new DateOnly(2026, 11, 15), -99.99m, "NETFLIX"),
            new StatementRow(new DateOnly(2026, 11, 16), 10.00m, "HEDIYE PUAN"));
    }

    [Fact]
    public void Read_cardStatement_skipsPaymentsAndSummaryLines()
    {
        var rows = reader.Read(CardStatement(
            Line("10.11.2026", "ÖDEME - TEŞEKKÜR EDERİZ", "-2.000,00"),
            Line("10.11.2026", "Kredi Kartı Ödemesi", "-500,00"),
            Line("23.11.2026", "Dönem Borcu", "342,05"),
            Line("03.12.2026", "Asgari Ödeme Tutarı", "68,41"),
            Line("Toplam", "1.260,55"),
            Line("Son Ödeme Tarihi", "03.12.2026")));

        rows.Should().BeEmpty();
    }

    [Fact]
    public void Read_accountStatement_minusIsSpendingAndTheBalanceColumnIsIgnored()
    {
        var rows = reader.Read(AccountStatement(
            Line("13.11.2026", "MARKET", "-45,90", "1.000,00"),
            Line("14.11.2026", "MAAŞ", "25.000,00", "26.000,00")));

        rows.Should().Equal(
            new StatementRow(new DateOnly(2026, 11, 13), -45.90m, "MARKET"),
            new StatementRow(new DateOnly(2026, 11, 14), 25000.00m, "MAAŞ"));
    }

    [Fact]
    public void Read_alacakAndBorcMarkers_decideTheDirection()
    {
        var rows = reader.Read(AccountStatement(
            Line("13.11.2026", "EFT", "150,00 B"),
            Line("14.11.2026", "HAVALE", "300,00 A")));

        rows.Select(r => r.SignedAmount).Should().Equal(-150.00m, 300.00m);
    }

    [Theory]
    [InlineData("13/11/2026")]
    [InlineData("13.11.2026")]
    [InlineData("13-11-2026")]
    [InlineData("2026-11-13")]
    [InlineData("13 Kasım 2026")]
    public void Read_dateFormats_areRecognised(string date)
    {
        reader.Read(CardStatement(Line(date, "MIGROS", "45,90"))).Should().ContainSingle()
            .Which.OccurredOn.Should().Be(new DateOnly(2026, 11, 13));
    }

    [Fact]
    public void Read_valueDateNextToTheDate_isNotPartOfTheDescription()
    {
        reader.Read(CardStatement(Line("13.11.2026", "14.11.2026", "MIGROS", "45,90"))).Should().ContainSingle()
            .Which.Description.Should().Be("MIGROS");
    }

    [Fact]
    public void Read_dateAndDescriptionInOneCell_areSplit()
    {
        reader.Read(CardStatement(Line("13.11.2026 MIGROS", "45,90"))).Should().ContainSingle()
            .Which.Description.Should().Be("MIGROS");
    }

    [Fact]
    public void Read_linesThatDoNotStartWithADateOrHaveNoAmount_areSkipped()
    {
        reader.Read(CardStatement(
            Line("MIGROS", "13.11.2026", "45,90"),
            Line("13.11.2026", "Bilgi satırı"),
            Line("31.02.2026", "Hatalı tarih", "10,00"))).Should().BeEmpty();
    }

    [Fact]
    public void CardLastFour_readsMaskedCardNumbers()
    {
        reader.CardLastFour(CardStatement(Line("Kart No", "4282 20** **** 1234"))).Should().Be("1234");
        reader.CardLastFour(CardStatement(Line("13.11.2026", "MIGROS", "45,90"))).Should().BeNull();
    }

    private static StatementLine At(params (int Column, string Text)[] cells)
        => new(0, cells.Select(c => new StatementCell(c.Column * 100, c.Column * 100 + 50, c.Text)).ToList());

    [Fact]
    public void Read_accountStatementWithDebitCreditAndBalanceColumns_usesTheColumns()
    {
        var statement = Statement(
            "Hesap Ekstresi",
            At((0, "Tarih"), (1, "Açıklama"), (2, "Borç"), (3, "Alacak"), (4, "Bakiye")),
            At((0, "13.11.2026"), (1, "MARKET ALIŞVERİŞİ"), (2, "45,90"), (4, "1.000,00")),
            At((0, "14.11.2026"), (1, "MAAŞ ÖDEMESİ"), (3, "25.000,00"), (4, "26.000,00")),
            At((0, "15.11.2026"), (1, "KREDİ KARTI ÖDEMESİ"), (2, "2.000,00"), (4, "24.000,00")),
            At((0, "16.11.2026"), (1, "Devreden Bakiye"), (4, "24.000,00")));

        reader.Read(statement).Should().Equal(
            new StatementRow(new DateOnly(2026, 11, 13), -45.90m, "MARKET ALIŞVERİŞİ"),
            new StatementRow(new DateOnly(2026, 11, 14), 25000.00m, "MAAŞ ÖDEMESİ"),
            new StatementRow(new DateOnly(2026, 11, 15), -2000.00m, "KREDİ KARTI ÖDEMESİ"));
    }

    [Fact]
    public void Read_accountStatementWithSignedAmountAndBalance_ignoresTheBalance()
    {
        var statement = Statement(
            "TR12 0006 2000 0000 0000 0000 00 IBAN",
            At((0, "Tarih"), (1, "Açıklama"), (2, "İşlem Tutarı"), (3, "Bakiye")),
            At((0, "13.11.2026"), (1, "FATURA"), (2, "-312,40"), (3, "-5,00")),
            At((0, "14.11.2026"), (1, "GELEN EFT"), (2, "1.500,00"), (3, "1.495,00")));

        reader.Read(statement).Select(r => r.SignedAmount).Should().Equal(-312.40m, 1500.00m);
    }

    [Fact]
    public void Read_headerOnTheFirstPage_appliesToLaterPages()
    {
        var statement = new StatementText(string.Empty, [
            new StatementPage(1, [At((0, "Tarih"), (1, "Açıklama"), (2, "Borç"), (3, "Alacak"), (4, "Bakiye"))]),
            new StatementPage(2, [At((0, "14.11.2026"), (1, "MAAŞ"), (3, "25.000,00"), (4, "26.000,00"))]),
        ]);

        reader.Read(statement).Should().ContainSingle().Which.SignedAmount.Should().Be(25000.00m);
    }
}
