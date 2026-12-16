using FinSight.Modules.Finance.Dtos;
using FinSight.UnitTests.Support;
using CardEntity = FinSight.Modules.Finance.Entities.Card;

namespace FinSight.UnitTests.Finance;

public class CardTests
{
    private static NewCard Credit(decimal limit = 1000m, decimal available = 400m)
        => new(CardType.CREDIT, "  Axess   Gold ", "Akbank", "1234", "#c8102e", null, limit, available);

    [Fact]
    public void Create_normalizesTextAndColor()
    {
        var card = CardEntity.Create(1, Credit(), TestClock.Start);

        card.Name.Should().Be("Axess Gold");
        card.Color.Should().Be("#C8102E");
        card.AmountsUpdatedAt.Should().Be(TestClock.Start.ToUniversalTime());
    }

    [Theory]
    [InlineData(1000, 400, 600, 60.0)]
    [InlineData(1000, 1000, 0, 0.0)]
    [InlineData(1000, 0, 1000, 100.0)]
    [InlineData(3, 2, 1, 33.3)]
    [InlineData(3, 1, 2, 66.7)]
    public void Usage_isComputedFromLimits(decimal limit, decimal available, decimal used, decimal percent)
    {
        var card = CardEntity.Create(1, Credit(limit, available), TestClock.Start);

        card.UsedAmount.Should().Be(used);
        card.UsagePercent.Should().Be(percent);
    }

    [Fact]
    public void DebitCard_hasNoUsage()
    {
        var card = CardEntity.Create(1, new NewCard(CardType.DEBIT, "Vadesiz", "Ziraat", null, "#00AA00", 50m, null, null), TestClock.Start);

        card.UsedAmount.Should().BeNull();
        card.UsagePercent.Should().BeNull();
    }

    [Fact]
    public void SetAmounts_onlyMovesTimestampWhenAmountsChange()
    {
        var card = CardEntity.Create(1, Credit(), TestClock.Start);
        var later = TestClock.Start.AddHours(1);

        card.SetAmounts(CardType.CREDIT, null, 1000m, 400m, later);
        card.AmountsUpdatedAt.Should().Be(TestClock.Start.ToUniversalTime());

        card.SetAmounts(CardType.CREDIT, null, 1000m, 300m, later);
        card.AmountsUpdatedAt.Should().Be(later.ToUniversalTime());
    }

    [Theory]
    [InlineData(CardType.DEBIT, null, null, null, "balance")]
    [InlineData(CardType.DEBIT, "-1", null, null, "balance")]
    [InlineData(CardType.DEBIT, "1", "10", null, "creditLimit")]
    [InlineData(CardType.DEBIT, "1", null, "5", "availableLimit")]
    [InlineData(CardType.CREDIT, "1", "10", "5", "balance")]
    [InlineData(CardType.CREDIT, null, null, "5", "creditLimit")]
    [InlineData(CardType.CREDIT, null, "0", "0", "creditLimit")]
    [InlineData(CardType.CREDIT, null, "10", null, "availableLimit")]
    [InlineData(CardType.CREDIT, null, "10", "-1", "availableLimit")]
    [InlineData(CardType.CREDIT, null, "10", "11", "availableLimit")]
    public void ValidateAmounts_reportsTheWrongField(CardType type, string? balance, string? limit, string? available, string field)
    {
        static decimal? D(string? s) => s is null ? null : decimal.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

        CardEntity.ValidateAmounts(type, D(balance), D(limit), D(available)).Should().ContainKey(field);
        var act = () => CardEntity.Create(1, new NewCard(type, "A", "B", null, "#000000", D(balance), D(limit), D(available)), TestClock.Start);
        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("123")]
    [InlineData("12345")]
    [InlineData("12a4")]
    public void LastFour_mustBeFourDigits(string lastFour)
    {
        var act = () => CardEntity.Create(1, Credit() with { LastFour = lastFour }, TestClock.Start);

        act.Should().Throw<ArgumentException>();
    }
}
