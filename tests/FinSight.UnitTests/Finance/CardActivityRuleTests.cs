using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Entities;

namespace FinSight.UnitTests.Finance;

public class CardActivityRuleTests
{
    private static readonly DateTimeOffset Updated = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Counts_addedLaterOnSameDay() =>
        CardActivityRule.Counts(Updated, new DateOnly(2026, 12, 16), Updated.AddMinutes(5)).Should().BeTrue();

    [Fact]
    public void Counts_addedLaterWithLaterDate() =>
        CardActivityRule.Counts(Updated, new DateOnly(2026, 12, 20), Updated.AddDays(4)).Should().BeTrue();

    [Fact]
    public void DoesNotCount_addedBeforeManualUpdate() =>
        CardActivityRule.Counts(Updated, new DateOnly(2026, 12, 16), Updated.AddMinutes(-5)).Should().BeFalse();

    [Fact]
    public void DoesNotCount_olderDateAddedLater() =>
        CardActivityRule.Counts(Updated, new DateOnly(2026, 12, 15), Updated.AddHours(1)).Should().BeFalse();

    [Fact]
    public void StartDay_usesUtc() =>
        CardActivityRule.StartDay(new DateTimeOffset(2026, 12, 17, 1, 0, 0, TimeSpan.FromHours(3))).Should().Be(new DateOnly(2026, 12, 16));

    [Theory]
    [InlineData(CategoryType.EXPENSE, -40)]
    [InlineData(CategoryType.INCOME, 40)]
    public void Signed_expenseLowersIncomeRaises(CategoryType type, decimal expected) =>
        CardActivityRule.Signed(type, 40m).Should().Be(expected);
}
