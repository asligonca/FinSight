using FinSight.Modules.Analytics.Controllers;
using FinSight.Modules.Analytics.Dtos;
using FinSight.Modules.Analytics.Exceptions;
using FinSight.Modules.Analytics.Services;
using FinSight.Modules.Finance.Dtos;
using FinSight.SharedKernel.Text;
using FinSight.UnitTests.Support;

namespace FinSight.UnitTests.Analytics;

public class AnalyticsServiceTests
{
    private static readonly YearMonth December = new(2026, 12);

    private readonly FakeFinance _finance = new FakeFinance()
        .Category(1, "Market")
        .Category(2, "Eğlence")
        .Category(3, "Maaş", CategoryType.INCOME);

    private Task<AnalyticsOverview> OverviewAsync(int months) => new AnalyticsService(_finance).GetOverviewAsync(1, new AnalyticsQuery(December, months));

    [Fact]
    public async Task Overview_coversTheRequestedMonthsAcrossTheYear()
    {
        var result = await new AnalyticsService(_finance).GetOverviewAsync(1, new AnalyticsQuery(new YearMonth(2027, 2), 4));

        result.From.Should().Be("2026-11");
        result.To.Should().Be("2027-02");
        result.Months.Select(m => m.Month).Should().Equal("2026-11", "2026-12", "2027-01", "2027-02");
    }

    [Fact]
    public async Task Overview_withoutData_hasZerosAndNoInsights()
    {
        var result = await OverviewAsync(6);

        result.ActiveMonths.Should().Be(0);
        result.Totals.Should().Be(new PeriodTotals(0m, 0m, 0m, null));
        result.MonthlyAverage.Should().Be(new PeriodTotals(0m, 0m, 0m, null));
        result.ExpenseCategories.Should().BeEmpty();
        result.Insights.Should().BeEmpty();
    }

    [Fact]
    public async Task Overview_averagesOnlyMonthsWithTransactions()
    {
        _finance.Spend("2026-11", 3, 1000m).Spend("2026-11", 1, 400m)
            .Spend("2026-12", 3, 1000m).Spend("2026-12", 1, 200m).Spend("2026-12", 2, 200m);

        var result = await OverviewAsync(6);

        result.ActiveMonths.Should().Be(2);
        result.Totals.Should().Be(new PeriodTotals(2000m, 800m, 1200m, 60.0m));
        result.MonthlyAverage.Should().Be(new PeriodTotals(1000m, 400m, 600m, 60.0m));
        result.ExpenseCategories.Select(c => c.Name).Should().Equal("Market", "Eğlence");
        result.ExpenseCategories[0].Share.Should().Be(75.0m);
        result.ExpenseCategories[0].MonthlyAverage.Should().Be(300m);
        result.ExpenseCategories[0].MonthlyTotals.Should().Equal(0m, 0m, 0m, 0m, 400m, 200m);
    }

    [Fact]
    public async Task Insights_reportOverspendingIncreaseAndTopCategory()
    {
        _finance.Spend("2026-10", 1, 1000m).Spend("2026-10", 2, 200m)
            .Spend("2026-11", 1, 1000m).Spend("2026-11", 2, 200m)
            .Spend("2026-12", 3, 1500m).Spend("2026-12", 1, 1100m).Spend("2026-12", 2, 500m);

        var result = await OverviewAsync(3);

        result.Insights.Select(i => i.Type).Should().Equal(InsightType.OVERSPENT, InsightType.CATEGORY_INCREASE, InsightType.TOP_CATEGORY);
        result.Insights[0].Amount.Should().Be(100m);
        result.Insights[1].Should().Be(new Insight(InsightType.CATEGORY_INCREASE, "2026-12", 300m, 150.0m, 2, "Eğlence"));
        result.Insights[2].CategoryName.Should().Be("Market");
    }

    [Fact]
    public async Task Insights_increaseNeedsTwoEarlierMonths()
    {
        _finance.Spend("2026-11", 1, 100m).Spend("2026-12", 1, 5000m);

        var result = await OverviewAsync(6);

        result.Insights.Select(i => i.Type).Should().Equal(InsightType.TOP_CATEGORY);
    }

    [Fact]
    public void Parser_defaultsToSixMonths()
    {
        new AnalyticsRequestParser().ParseOverview("2026-12", null).Should().Be(new AnalyticsQuery(December, 6));
        new AnalyticsRequestParser().ParseOverview("2026-12", "24").Should().Be(new AnalyticsQuery(December, 24));
    }

    [Theory]
    [InlineData(null, "6")]
    [InlineData("2026-00", "6")]
    [InlineData("2026-12", "0")]
    [InlineData("2026-12", "25")]
    [InlineData("2026-12", "x")]
    public void Parser_invalidQuery_isRejected(string? to, string? months)
    {
        var act = () => new AnalyticsRequestParser().ParseOverview(to, months);

        act.Should().Throw<AnalyticsValidationException>();
    }
}
