namespace FinSight.Modules.Analytics.Dtos;

public sealed record Insight(
    InsightType Type,
    string Month,
    decimal Amount,
    decimal? Percent = null,
    long? CategoryId = null,
    string? CategoryName = null);
