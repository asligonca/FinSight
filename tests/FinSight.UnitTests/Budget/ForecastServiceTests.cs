using FinSight.Modules.Budget.Services;
using FinSight.Modules.Finance.Dtos;
using FinSight.SharedKernel.Text;
using FinSight.UnitTests.Support;

namespace FinSight.UnitTests.Budget;

public class ForecastServiceTests
{
    private readonly FakeFinance _finance = new FakeFinance()
        .Category(1, "Market")
        .Category(2, "Seyahat")
        .Category(3, "Eski", archived: true)
        .Category(4, "Maaş", CategoryType.INCOME);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private ForecastService Service() => new(_finance, _finance, new FixedClock(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void WeightedAverage_givesRecentMonthsMoreWeight()
    {
        ForecastCalculator.WeightedAverage([]).Should().Be(0m);
        ForecastCalculator.WeightedAverage([100m]).Should().Be(100m);
        ForecastCalculator.WeightedAverage([100m, 200m, 300m]).Should().Be(233.33m);
        ForecastCalculator.WeightedAverage([300m, 200m, 100m]).Should().Be(166.67m);
    }

    [Fact]
    public void Suggest_roundsUpToTens()
    {
        ForecastCalculator.Suggest(0m).Should().Be(0m);
        ForecastCalculator.Suggest(230m).Should().Be(230m);
        ForecastCalculator.Suggest(230.01m).Should().Be(240m);
    }

    [Fact]
    public async Task Forecast_nextMonth_usesOnlyCompletedMonths()
    {
        _finance.Spend("2026-10", 1, 100m).Spend("2026-11", 1, 200m).Spend("2026-12", 1, 9000m);

        var result = await Service().GetForecastAsync(1, new YearMonth(2027, 1));

        _finance.RequestedMonths.Should().Equal("2026-06", "2026-07", "2026-08", "2026-09", "2026-10", "2026-11");
        result.Month.Should().Be("2027-01");
        result.BasedOnMonths.Should().Equal("2026-10", "2026-11");
        result.Total.Should().Be(166.67m);
        result.Categories.Single().SuggestedBudget.Should().Be(170m);
    }

    [Fact]
    public async Task Forecast_pastMonth_usesTheMonthsBeforeIt()
    {
        await Service().GetForecastAsync(1, new YearMonth(2026, 3));

        _finance.RequestedMonths.Should().Equal("2025-09", "2025-10", "2025-11", "2025-12", "2026-01", "2026-02");
    }

    [Fact]
    public async Task Forecast_countsMonthsWithoutTheCategoryAsZero_andIgnoresIncomeAndArchived()
    {
        _finance.Spend("2026-10", 2, 300m).Spend("2026-11", 1, 50m).Spend("2026-11", 3, 500m).Spend("2026-11", 4, 9000m);

        var result = await Service().GetForecastAsync(1, new YearMonth(2026, 12));

        result.Categories.Select(c => c.CategoryId).Should().Equal(2L, 1L);
        result.Categories.Select(c => c.Forecast).Should().Equal(100m, 33.33m);
        result.Total.Should().Be(133.33m);
    }

    [Fact]
    public async Task Forecast_withoutHistory_isEmpty()
    {
        var result = await Service().GetForecastAsync(1, new YearMonth(2026, 12));

        result.BasedOnMonths.Should().BeEmpty();
        result.Categories.Should().BeEmpty();
        result.Total.Should().Be(0m);
    }
}
