using FinSight.Modules.Analytics.Dtos;

namespace FinSight.Modules.Analytics.Services;

internal static class HealthScorer
{
    private const decimal SavingsTarget = 20m;
    private const decimal StableVariation = 10m;
    private const decimal UnstableVariation = 50m;
    private const decimal TrendLimit = 30m;
    private const decimal BalancedShare = 40m;
    private const decimal ConcentratedShare = 80m;

    public static HealthScore Score(AnalyticsOverview overview)
    {
        var months = overview.Months;
        var last = months[^1];
        if (last.TransactionCount == 0 || last.Income <= 0)
        {
            return new HealthScore(last.Month, null, null, []);
        }

        var factors = new List<HealthFactor> { Savings(last) };
        AddIfPresent(factors, Stability(months));
        AddIfPresent(factors, Trend(months));
        AddIfPresent(factors, Balance(overview, last));

        var weights = factors.Sum(f => f.Weight);
        var score = (int)Math.Round(factors.Sum(f => (decimal)f.Score * f.Weight) / weights, MidpointRounding.AwayFromZero);
        return new HealthScore(last.Month, score, LevelOf(score), factors);
    }

    internal static HealthLevel LevelOf(int score) => score switch
    {
        >= 80 => HealthLevel.EXCELLENT,
        >= 60 => HealthLevel.GOOD,
        >= 40 => HealthLevel.FAIR,
        _ => HealthLevel.POOR,
    };

    private static void AddIfPresent(List<HealthFactor> factors, HealthFactor? factor)
    {
        if (factor is not null)
        {
            factors.Add(factor);
        }
    }

    private static HealthFactor Savings(MonthlyTrend last)
    {
        var rate = last.SavingsRate ?? 0m;
        return new HealthFactor(HealthFactorType.SAVINGS_RATE, Scale(rate, 0m, SavingsTarget), 40, rate);
    }

    private static HealthFactor? Stability(IReadOnlyList<MonthlyTrend> months)
    {
        var expenses = months.Where(m => m.TransactionCount > 0).Select(m => (double)m.Expense).ToList();
        if (expenses.Count < 2)
        {
            return null;
        }
        var mean = expenses.Average();
        if (mean <= 0)
        {
            return null;
        }
        var deviation = Math.Sqrt(expenses.Sum(e => (e - mean) * (e - mean)) / expenses.Count);
        var variation = decimal.Round((decimal)(deviation / mean * 100), 1, MidpointRounding.AwayFromZero);
        return new HealthFactor(HealthFactorType.SPENDING_STABILITY, Scale(variation, UnstableVariation, StableVariation), 20, variation);
    }

    private static HealthFactor? Trend(IReadOnlyList<MonthlyTrend> months)
    {
        var earlier = months.Take(months.Count - 1).Where(m => m.TransactionCount > 0).ToList();
        if (earlier.Count == 0)
        {
            return null;
        }
        var average = earlier.Average(m => m.Expense);
        if (average <= 0)
        {
            return null;
        }
        var change = decimal.Round((months[^1].Expense - average) * 100m / average, 1, MidpointRounding.AwayFromZero);
        return new HealthFactor(HealthFactorType.SPENDING_TREND, Scale(change, TrendLimit, 0m), 20, change);
    }

    private static HealthFactor? Balance(AnalyticsOverview overview, MonthlyTrend last)
    {
        if (last.Expense <= 0 || overview.ExpenseCategories.Count == 0)
        {
            return null;
        }
        var top = overview.ExpenseCategories.Max(c => c.MonthlyTotals[^1]);
        var share = decimal.Round(top * 100m / last.Expense, 1, MidpointRounding.AwayFromZero);
        return new HealthFactor(HealthFactorType.CATEGORY_BALANCE, Scale(share, ConcentratedShare, BalancedShare), 20, share);
    }

    private static int Scale(decimal value, decimal zeroAt, decimal fullAt)
    {
        var ratio = (value - zeroAt) / (fullAt - zeroAt);
        return (int)Math.Round(Math.Clamp(ratio, 0m, 1m) * 100m, MidpointRounding.AwayFromZero);
    }
}
