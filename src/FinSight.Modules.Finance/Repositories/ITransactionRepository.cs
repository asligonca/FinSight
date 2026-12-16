using FinSight.Modules.Finance.Dtos;
using TransactionEntity = FinSight.Modules.Finance.Entities.Transaction;

namespace FinSight.Modules.Finance.Repositories;

internal interface ITransactionRepository
{
    Task<TransactionEntity?> FindAsync(long userId, long id, CancellationToken cancellationToken);

    Task<TransactionResponse?> FindDetailAsync(long userId, long id, CancellationToken cancellationToken);

    Task<(List<TransactionResponse> Items, int TotalCount)> ListAsync(long userId, TransactionListQuery query, CancellationToken cancellationToken);

    Task<List<CategoryTotal>> GetCategoryTotalsAsync(long userId, DateOnly start, DateOnly end, CancellationToken cancellationToken);

    Task<PreviousMonthTotals> GetTotalsAsync(long userId, DateOnly start, DateOnly end, CancellationToken cancellationToken);

    void Add(TransactionEntity transaction);

    void Remove(TransactionEntity transaction);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
