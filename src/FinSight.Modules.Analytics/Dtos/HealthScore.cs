namespace FinSight.Modules.Analytics.Dtos;

public sealed record HealthScore(
    string Month,
    int? Score,
    HealthLevel? Level,
    IReadOnlyList<HealthFactor> Factors);
