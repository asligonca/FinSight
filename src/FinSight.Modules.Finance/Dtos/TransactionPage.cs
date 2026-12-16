namespace FinSight.Modules.Finance.Dtos;

public sealed record TransactionPage(IReadOnlyList<TransactionResponse> Items, int Page, int PageSize, int TotalCount);
