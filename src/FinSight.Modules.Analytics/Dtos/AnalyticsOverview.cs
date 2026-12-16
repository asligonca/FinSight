namespace FinSight.Modules.Analytics.Dtos;

public sealed record AnalyticsOverview(
    string From,
    string To,
    int ActiveMonths,
    PeriodTotals Totals,
    PeriodTotals MonthlyAverage,
    IReadOnlyList<MonthlyTrend> Months,
    IReadOnlyList<CategoryTrend> ExpenseCategories,
    IReadOnlyList<Insight> Insights);
