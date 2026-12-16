namespace FinSight.Modules.Finance.Dtos;

public sealed record CategorySummary(
    long CategoryId,
    string Name,
    string Color,
    string Icon,
    CategoryType Type,
    decimal Total,
    int Count,
    decimal Share);
