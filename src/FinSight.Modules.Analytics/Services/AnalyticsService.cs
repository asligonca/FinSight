using FinSight.Modules.Analytics.Dtos;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Services;
using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Analytics.Services;

internal sealed class AnalyticsService(ITransactionService transactionService) : IAnalyticsService
{
    public async Task<AnalyticsOverview> GetOverviewAsync(long userId, AnalyticsQuery query, CancellationToken cancellationToken = default)
    {
        var from = query.To.AddMonths(1 - query.Months);
        var summaries = new List<MonthlySummary>(query.Months);
        for (var i = 0; i < query.Months; i++)
        {
            var month = from.AddMonths(i);
            summaries.Add(await transactionService.GetMonthlySummaryAsync(userId, month.Year, month.Month, cancellationToken));
        }

        var activeMonths = summaries.Count(s => s.TransactionCount > 0);
        var income = summaries.Sum(s => s.Income);
        var expense = summaries.Sum(s => s.Expense);
        var categories = CategoryTrends(summaries, expense, activeMonths);

        return new AnalyticsOverview(
            from.ToString(),
            query.To.ToString(),
            activeMonths,
            Totals(income, expense),
            Totals(Average(income, activeMonths), Average(expense, activeMonths)),
            summaries.Select(s => new MonthlyTrend(s.Month, s.Income, s.Expense, s.Balance, SavingsRate(s.Income, s.Expense), s.TransactionCount)).ToList(),
            categories,
            InsightFinder.Find(summaries, categories));
    }

    public async Task<HealthScore> GetHealthAsync(long userId, YearMonth month, CancellationToken cancellationToken = default)
        => HealthScorer.Score(await GetOverviewAsync(userId, new AnalyticsQuery(month, AnalyticsLimits.HealthMonths), cancellationToken));

    private static List<CategoryTrend> CategoryTrends(List<MonthlySummary> summaries, decimal expense, int activeMonths)
    {
        var rows = summaries
            .SelectMany((summary, index) => summary.ByCategory.Select(category => (Index: index, Category: category)))
            .Where(r => r.Category.Type == CategoryType.EXPENSE);

        var trends = new List<CategoryTrend>();
        foreach (var group in rows.GroupBy(r => r.Category.CategoryId))
        {
            var monthly = new decimal[summaries.Count];
            foreach (var (index, category) in group)
            {
                monthly[index] = category.Total;
            }
            var info = group.Last().Category;
            var total = monthly.Sum();
            trends.Add(new CategoryTrend(info.CategoryId, info.Name, info.Color, info.Icon, total, Percent(total, expense), Average(total, activeMonths), monthly));
        }
        return [.. trends.OrderByDescending(t => t.Total).ThenBy(t => t.CategoryId)];
    }

    private static PeriodTotals Totals(decimal income, decimal expense)
        => new(income, expense, income - expense, SavingsRate(income, expense));

    private static decimal? SavingsRate(decimal income, decimal expense)
        => income > 0 ? Percent(income - expense, income) : null;

    private static decimal Average(decimal total, int months)
        => months == 0 ? 0m : decimal.Round(total / months, 2, MidpointRounding.AwayFromZero);

    internal static decimal Percent(decimal part, decimal whole)
        => whole == 0 ? 0m : decimal.Round(part * 100m / whole, 1, MidpointRounding.AwayFromZero);
}
