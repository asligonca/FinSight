namespace FinSight.Modules.Finance.Dtos;

public sealed record TransactionListQuery(
    DateOnly? From = null,
    DateOnly? To = null,
    CategoryType? Type = null,
    long? CategoryId = null,
    string? Search = null,
    int Page = 1,
    int PageSize = FinanceLimits.DefaultPageSize,
    long? CardId = null);
