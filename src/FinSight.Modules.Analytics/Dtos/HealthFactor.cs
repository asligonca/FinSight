namespace FinSight.Modules.Analytics.Dtos;

public sealed record HealthFactor(HealthFactorType Type, int Score, int Weight, decimal Value);
