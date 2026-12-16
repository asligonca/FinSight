using FinSight.Modules.Analytics.Controllers;
using FinSight.Modules.Analytics.Dtos;
using FinSight.Modules.Analytics.Exceptions;
using FinSight.Modules.Analytics.Services;
using FinSight.Modules.Finance.Dtos;
using FinSight.SharedKernel.Text;
using FinSight.UnitTests.Support;

namespace FinSight.UnitTests.Analytics;

public class HealthScorerTests
{
    private static readonly YearMonth December = new(2026, 12);

    private readonly FakeFinance _finance = new FakeFinance()
        .Category(1, "Market")
        .Category(2, "Eğlence")
        .Category(3, "Maaş", CategoryType.INCOME);

    private Task<HealthScore> HealthAsync() => new AnalyticsService(_finance).GetHealthAsync(1, December);

    [Fact]
    public async Task Health_withoutTransactions_hasNoScore()
    {
        var result = await HealthAsync();

        result.Month.Should().Be("2026-12");
        result.Score.Should().BeNull();
        result.Level.Should().BeNull();
        result.Factors.Should().BeEmpty();
    }

    [Fact]
    public async Task Health_withoutIncomeInTheMonth_hasNoScore()
    {
        _finance.Spend("2026-12", 1, 400m);

        var result = await HealthAsync();

        result.Score.Should().BeNull();
    }

    [Fact]
    public async Task Health_steadySaver_isExcellent()
    {
        foreach (var month in new[] { "2026-09", "2026-10", "2026-11", "2026-12" })
        {
            _finance.Spend(month, 3, 10000m).Spend(month, 1, 1500m).Spend(month, 2, 1000m);
        }

        var result = await HealthAsync();

        result.Score.Should().Be(90);
        result.Level.Should().Be(HealthLevel.EXCELLENT);
        result.Factors.Should().Equal(
            new HealthFactor(HealthFactorType.SAVINGS_RATE, 100, 40, 75.0m),
            new HealthFactor(HealthFactorType.SPENDING_STABILITY, 100, 20, 0.0m),
            new HealthFactor(HealthFactorType.SPENDING_TREND, 100, 20, 0.0m),
            new HealthFactor(HealthFactorType.CATEGORY_BALANCE, 50, 20, 60.0m));
    }

    [Fact]
    public async Task Health_overspendingSpike_isPoor()
    {
        foreach (var month in new[] { "2026-09", "2026-10", "2026-11" })
        {
            _finance.Spend(month, 3, 1000m).Spend(month, 1, 500m);
        }
        _finance.Spend("2026-12", 3, 1000m).Spend("2026-12", 1, 1500m);

        var result = await HealthAsync();

        result.Score.Should().Be(0);
        result.Level.Should().Be(HealthLevel.POOR);
        result.Factors.Select(f => f.Score).Should().OnlyContain(s => s == 0);
    }

    [Fact]
    public async Task Health_firstMonth_usesOnlyTheFactorsItCanMeasure()
    {
        _finance.Spend("2026-12", 3, 1000m).Spend("2026-12", 1, 600m);

        var result = await HealthAsync();

        result.Factors.Select(f => f.Type).Should().Equal(HealthFactorType.SAVINGS_RATE, HealthFactorType.CATEGORY_BALANCE);
        result.Score.Should().Be(67);
        result.Level.Should().Be(HealthLevel.GOOD);
    }

    [Theory]
    [InlineData(100, HealthLevel.EXCELLENT)]
    [InlineData(80, HealthLevel.EXCELLENT)]
    [InlineData(79, HealthLevel.GOOD)]
    [InlineData(60, HealthLevel.GOOD)]
    [InlineData(59, HealthLevel.FAIR)]
    [InlineData(40, HealthLevel.FAIR)]
    [InlineData(39, HealthLevel.POOR)]
    [InlineData(0, HealthLevel.POOR)]
    public void LevelOf_usesFixedBands(int score, HealthLevel expected)
    {
        HealthScorer.LevelOf(score).Should().Be(expected);
    }

    [Fact]
    public void Parser_health_readsTheMonth()
    {
        new AnalyticsRequestParser().ParseHealth("2026-12").Should().Be(December);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-13")]
    [InlineData("12-2026")]
    public void Parser_health_rejectsBadMonths(string? month)
    {
        var act = () => new AnalyticsRequestParser().ParseHealth(month);

        act.Should().Throw<AnalyticsValidationException>();
    }
}
