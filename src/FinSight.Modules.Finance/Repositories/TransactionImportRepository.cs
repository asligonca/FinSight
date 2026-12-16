using FinSight.Modules.Finance.Dtos;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using CategoryEntity = FinSight.Modules.Finance.Entities.Category;
using TransactionEntity = FinSight.Modules.Finance.Entities.Transaction;
using TransactionImportEntity = FinSight.Modules.Finance.Entities.TransactionImport;

namespace FinSight.Modules.Finance.Repositories;

internal sealed class TransactionImportRepository(FinSightDbContext db) : ITransactionImportRepository
{
    internal const int DescriptionLookupLimit = 10_000;

    private DbSet<TransactionImportEntity> Imports => db.Set<TransactionImportEntity>();

    private DbSet<TransactionEntity> Transactions => db.Set<TransactionEntity>();

    public Task<List<ImportSummary>> ListAsync(long userId, CancellationToken cancellationToken)
        => Imports.AsNoTracking()
            .Where(i => i.UserId == userId)
            .OrderByDescending(i => i.CreatedAt)
            .ThenByDescending(i => i.Id)
            .Select(i => new ImportSummary(i.Id, i.FileName, i.RowCount, i.CreatedAt))
            .ToListAsync(cancellationToken);

    public Task<TransactionImportEntity?> FindAsync(long userId, long id, CancellationToken cancellationToken)
        => Imports.FirstOrDefaultAsync(i => i.Id == id && i.UserId == userId, cancellationToken);

    public async Task<HashSet<string>> FindExistingFingerprintsAsync(long userId, IReadOnlyCollection<string> fingerprints, CancellationToken cancellationToken)
    {
        if (fingerprints.Count == 0)
        {
            return [];
        }
        var found = await Transactions.AsNoTracking()
            .Where(t => t.UserId == userId && t.ImportFingerprint != null && fingerprints.Contains(t.ImportFingerprint))
            .Select(t => t.ImportFingerprint!)
            .ToListAsync(cancellationToken);
        return new HashSet<string>(found, StringComparer.Ordinal);
    }

    public async Task<HashSet<TransactionKey>> ListManualKeysAsync(long userId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var keys = await Transactions.AsNoTracking()
            .Where(t => t.UserId == userId && t.Source == TransactionSource.MANUAL && t.OccurredOn >= from && t.OccurredOn <= to)
            .Select(t => new TransactionKey(t.OccurredOn, t.Type, t.Amount))
            .Distinct()
            .ToListAsync(cancellationToken);
        return [.. keys];
    }

    public Task<List<DescriptionCategory>> ListRecentDescriptionCategoriesAsync(long userId, CancellationToken cancellationToken)
        => (from t in Transactions.AsNoTracking()
            join c in db.Set<CategoryEntity>().AsNoTracking() on t.CategoryId equals c.Id
            where t.UserId == userId && c.UserId == userId && c.ArchivedAt == null && t.Description != null
            orderby t.OccurredOn descending, t.Id descending
            select new DescriptionCategory(t.Description!, t.Type, t.CategoryId))
            .Take(DescriptionLookupLimit)
            .ToListAsync(cancellationToken);

    public void Add(TransactionImportEntity import) => Imports.Add(import);

    public void Add(TransactionEntity transaction) => Transactions.Add(transaction);

    public void Remove(TransactionImportEntity import) => Imports.Remove(import);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
