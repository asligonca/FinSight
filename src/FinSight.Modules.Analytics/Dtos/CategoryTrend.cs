namespace FinSight.Modules.Analytics.Dtos;

public sealed record CategoryTrend(
    long CategoryId,
    string Name,
    string Color,
    string Icon,
    decimal Total,
    decimal Share,
    decimal MonthlyAverage,
    IReadOnlyList<decimal> MonthlyTotals);
