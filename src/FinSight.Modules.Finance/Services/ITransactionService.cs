using FinSight.Modules.Finance.Dtos;

namespace FinSight.Modules.Finance.Services;

public interface ITransactionService
{
    Task<TransactionPage> ListAsync(long userId, TransactionListQuery query, CancellationToken cancellationToken = default);

    Task<TransactionResponse> GetAsync(long userId, long transactionId, CancellationToken cancellationToken = default);

    Task<TransactionResponse> CreateAsync(long userId, NewTransaction transaction, CancellationToken cancellationToken = default);

    Task<TransactionResponse> UpdateAsync(long userId, long transactionId, TransactionUpdate update, CancellationToken cancellationToken = default);

    Task<MonthlySummary> GetMonthlySummaryAsync(long userId, int year, int month, CancellationToken cancellationToken = default);

    Task DeleteAsync(long userId, long transactionId, CancellationToken cancellationToken = default);
}
