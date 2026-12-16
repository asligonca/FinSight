namespace FinSight.Modules.Finance.Dtos;

public sealed record CategoryResponse(
    long Id,
    string Name,
    CategoryType Type,
    string Color,
    string Icon,
    bool Archived,
    DateTimeOffset CreatedAt);
