namespace FinSight.Modules.Finance.Dtos;

public sealed record NewTransaction(CategoryType Type, decimal Amount, DateOnly OccurredOn, long CategoryId, string? Description, long? CardId = null);
