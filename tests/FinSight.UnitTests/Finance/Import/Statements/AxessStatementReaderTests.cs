using FinSight.Modules.Finance.Services.Import.Statements;

namespace FinSight.UnitTests.Finance.Import.Statements;

public class AxessStatementReaderTests
{
    private readonly AxessStatementReader reader = new();

    private static StatementLine Line(params string[] cells)
        => new(0, cells.Select((c, i) => new StatementCell(i * 100, i * 100 + 50, c)).ToList());

    private static StatementText Statement(params StatementLine[] lines)
        => new(string.Empty, [new StatementPage(1, [Line("Axess Hesap Özetiniz"), .. lines])]);

    [Fact]
    public void CanRead_onlyAxessStatements()
    {
        reader.CanRead(Statement()).Should().BeTrue();
        reader.CanRead(new StatementText(string.Empty, [new StatementPage(1, [Line("Kira - Ayşe Yılmaz - Akbank")])])).Should().BeFalse();
        reader.CanRead(new StatementText(string.Empty, [new StatementPage(1, [Line("Garanti BBVA")])])).Should().BeFalse();
    }

    [Fact]
    public void Read_spending_isNegative()
    {
        var rows = reader.Read(Statement(Line("13/11/2026", "OPENAI *CHATGPT SUBSCR (orijinal tutar 24.00 $ )", "1,260.55")));

        rows.Should().Equal(new StatementRow(new DateOnly(2026, 11, 13), -1260.55m, "OPENAI *CHATGPT SUBSCR (orijinal tutar 24.00 $ )"));
    }

    [Fact]
    public void Read_refundMarkedWithMinus_isPositive()
    {
        var rows = reader.Read(Statement(Line("06/11/2026", "Üyelik Ücreti İptali", "918.50(-)")));

        rows.Should().Equal(new StatementRow(new DateOnly(2026, 11, 6), 918.50m, "Üyelik Ücreti İptali"));
    }

    [Fact]
    public void Read_cardPaymentsAndSummaryLines_areSkipped()
    {
        var rows = reader.Read(Statement(
            Line("Önceki Dönem Hesap Özeti Bakiyesi", "2,646.65"),
            Line("24/10/2026", "Akbank Mobil-Ödemeniz için teşekkürler", "2,646.65(-)"),
            Line("**** **** **** 9550 AD SOYAD Harcamaları"),
            Line("Genel Toplam", "342.05", "0.00"),
            Line("Son Ödeme Tarihi", "03/12/2026")));

        rows.Should().BeEmpty();
    }

    [Fact]
    public void Read_dateAndDescriptionInOneCell_areSplit()
    {
        var rows = reader.Read(Statement(Line("01/11/2026 MIGROS", "45.90")));

        rows.Should().Equal(new StatementRow(new DateOnly(2026, 11, 1), -45.90m, "MIGROS"));
    }

    [Fact]
    public void Read_installmentColumnsAfterTheAmount_areIgnored()
    {
        var rows = reader.Read(Statement(Line("02/11/2026", "TEKNOSA", "1,000.00", "5,000.00", "2/6")));

        rows.Should().ContainSingle().Which.SignedAmount.Should().Be(-1000.00m);
    }

    [Fact]
    public void Read_lineWithoutAmount_isSkipped()
    {
        reader.Read(Statement(Line("02/11/2026", "Bilgi satırı"))).Should().BeEmpty();
    }

    [Theory]
    [InlineData("5209 32** **** 9550")]
    [InlineData("**** **** **** 9550 AD SOYAD Harcamaları")]
    public void CardLastFour_readsTheMaskedCardNumber(string cell)
    {
        reader.CardLastFour(Statement(Line("Kart Numarası", cell))).Should().Be("9550");
    }

    [Fact]
    public void CardLastFour_withoutCardNumber_isNull()
    {
        reader.CardLastFour(Statement(Line("13/11/2026", "MIGROS", "45.90"))).Should().BeNull();
    }
}
