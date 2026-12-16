using FinSight.Modules.Finance.Dtos;
using TransactionEntity = FinSight.Modules.Finance.Entities.Transaction;
using TransactionImportEntity = FinSight.Modules.Finance.Entities.TransactionImport;

namespace FinSight.Modules.Finance.Repositories;

internal interface ITransactionImportRepository
{
    Task<List<ImportSummary>> ListAsync(long userId, CancellationToken cancellationToken);

    Task<TransactionImportEntity?> FindAsync(long userId, long id, CancellationToken cancellationToken);

    Task<HashSet<string>> FindExistingFingerprintsAsync(long userId, IReadOnlyCollection<string> fingerprints, CancellationToken cancellationToken);

    Task<HashSet<TransactionKey>> ListManualKeysAsync(long userId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    Task<List<DescriptionCategory>> ListRecentDescriptionCategoriesAsync(long userId, CancellationToken cancellationToken);

    void Add(TransactionImportEntity import);

    void Add(TransactionEntity transaction);

    void Remove(TransactionImportEntity import);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
