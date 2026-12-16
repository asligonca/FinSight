namespace FinSight.Modules.Finance.Dtos;

public sealed record TransactionUpdate(
    TransactionUpdate.Change<CategoryType>? Type,
    TransactionUpdate.Change<decimal>? Amount,
    TransactionUpdate.Change<DateOnly>? OccurredOn,
    TransactionUpdate.Change<long>? CategoryId,
    TransactionUpdate.Change<string?>? Description,
    TransactionUpdate.Change<long?>? CardId = null)
{
    public sealed record Change<T>(T Value);

    public bool IsEmpty => Type is null && Amount is null && OccurredOn is null && CategoryId is null && Description is null && CardId is null;
}
