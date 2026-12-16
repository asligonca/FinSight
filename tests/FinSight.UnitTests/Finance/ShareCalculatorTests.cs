using FinSight.Modules.Finance.Services;

namespace FinSight.UnitTests.Finance;

public class ShareCalculatorTests
{
    [Fact]
    public void Percentages_threeEqualParts_sumToExactlyOneHundred()
    {
        var result = ShareCalculator.Percentages([10m, 10m, 10m]);

        result.Should().Equal(33.4m, 33.3m, 33.3m);
        result.Sum().Should().Be(100.0m);
    }

    [Fact]
    public void Percentages_singleCategory_isOneHundred()
    {
        ShareCalculator.Percentages([42.5m]).Should().Equal(100.0m);
    }

    [Fact]
    public void Percentages_zeroTotals_areAllZero()
    {
        ShareCalculator.Percentages([0m, 0m]).Should().Equal(0m, 0m);
    }

    [Fact]
    public void Percentages_empty_isEmpty()
    {
        ShareCalculator.Percentages([]).Should().BeEmpty();
    }

    [Fact]
    public void Percentages_unevenParts_giveLeftoverToLargestRemainders()
    {
        var result = ShareCalculator.Percentages([1m, 2m, 4m]);

        result.Should().Equal(14.3m, 28.6m, 57.1m);
        result.Sum().Should().Be(100.0m);
    }

    [Fact]
    public void Percentages_manySmallParts_alwaysSumToOneHundred()
    {
        var totals = Enumerable.Range(1, 13).Select(i => (decimal)i * 7.31m).ToList();

        ShareCalculator.Percentages(totals).Sum().Should().Be(100.0m);
    }
}
