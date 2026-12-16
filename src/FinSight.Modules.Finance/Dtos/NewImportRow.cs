namespace FinSight.Modules.Finance.Dtos;

public sealed record NewImportRow(int Line, CategoryType Type, decimal Amount, DateOnly OccurredOn, long CategoryId, string? Description);
