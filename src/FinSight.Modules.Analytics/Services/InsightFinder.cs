using FinSight.Modules.Analytics.Dtos;
using FinSight.Modules.Finance.Dtos;

namespace FinSight.Modules.Analytics.Services;

internal static class InsightFinder
{
    public static IReadOnlyList<Insight> Find(IReadOnlyList<MonthlySummary> summaries, IReadOnlyList<CategoryTrend> categories)
    {
        var insights = new List<Insight>();
        var last = summaries[^1];

        if (last.Income > 0 && last.Expense > last.Income)
        {
            insights.Add(new Insight(InsightType.OVERSPENT, last.Month, last.Expense - last.Income));
        }
        insights.AddRange(Increases(summaries, categories, last.Month));
        if (categories.Count > 0)
        {
            var top = categories[0];
            insights.Add(new Insight(InsightType.TOP_CATEGORY, last.Month, top.Total, top.Share, top.CategoryId, top.Name));
        }
        return insights;
    }

    private static IEnumerable<Insight> Increases(IReadOnlyList<MonthlySummary> summaries, IReadOnlyList<CategoryTrend> categories, string month)
    {
        var earlier = Enumerable.Range(0, summaries.Count - 1).Where(i => summaries[i].TransactionCount > 0).ToList();
        if (earlier.Count < AnalyticsLimits.IncreaseMinHistory)
        {
            return [];
        }

        return categories
            .Select(c => (Category: c, Average: earlier.Average(i => c.MonthlyTotals[i]), Latest: c.MonthlyTotals[^1]))
            .Where(r => r.Average > 0
                        && r.Latest - r.Average >= AnalyticsLimits.IncreaseMinAmount
                        && (r.Latest - r.Average) * 100m >= r.Average * AnalyticsLimits.IncreasePercent)
            .OrderByDescending(r => r.Latest - r.Average)
            .Select(r => new Insight(
                InsightType.CATEGORY_INCREASE,
                month,
                decimal.Round(r.Latest - r.Average, 2, MidpointRounding.AwayFromZero),
                AnalyticsService.Percent(r.Latest - r.Average, r.Average),
                r.Category.CategoryId,
                r.Category.Name));
    }
}
