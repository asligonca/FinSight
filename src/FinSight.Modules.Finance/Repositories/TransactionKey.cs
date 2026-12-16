using FinSight.Modules.Finance.Dtos;

namespace FinSight.Modules.Finance.Repositories;

internal sealed record TransactionKey(DateOnly OccurredOn, CategoryType Type, decimal Amount);
