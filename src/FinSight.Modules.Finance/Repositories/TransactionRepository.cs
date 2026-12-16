using FinSight.Modules.Finance.Dtos;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using CategoryEntity = FinSight.Modules.Finance.Entities.Category;
using TransactionEntity = FinSight.Modules.Finance.Entities.Transaction;

namespace FinSight.Modules.Finance.Repositories;

internal sealed class TransactionRepository(FinSightDbContext db) : ITransactionRepository
{
    private const string LikeEscape = "\\";

    private DbSet<TransactionEntity> Transactions => db.Set<TransactionEntity>();

    public Task<TransactionEntity?> FindAsync(long userId, long id, CancellationToken cancellationToken)
        => Transactions.FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId, cancellationToken);

    public Task<TransactionResponse?> FindDetailAsync(long userId, long id, CancellationToken cancellationToken)
        => (from t in Transactions.AsNoTracking()
           join c in db.Set<CategoryEntity>().AsNoTracking() on t.CategoryId equals c.Id
           where t.Id == id && t.UserId == userId && c.UserId == userId
           select new TransactionResponse(t.Id, t.Type, t.Amount, t.OccurredOn, t.CategoryId, c.Name, c.Color, c.Icon, c.ArchivedAt != null, t.Description, t.CreatedAt, t.UpdatedAt))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<(List<TransactionResponse> Items, int TotalCount)> ListAsync(long userId, TransactionListQuery query, CancellationToken cancellationToken)
    {
        var filtered = from t in Transactions.AsNoTracking()
                       join c in db.Set<CategoryEntity>().AsNoTracking() on t.CategoryId equals c.Id
                       where t.UserId == userId && c.UserId == userId
                       select new { Transaction = t, Category = c };
        if (query.From is { } from)
        {
            filtered = filtered.Where(r => r.Transaction.OccurredOn >= from);
        }
        if (query.To is { } to)
        {
            filtered = filtered.Where(r => r.Transaction.OccurredOn <= to);
        }
        if (query.Type is { } type)
        {
            filtered = filtered.Where(r => r.Transaction.Type == type);
        }
        if (query.CategoryId is { } categoryId)
        {
            filtered = filtered.Where(r => r.Transaction.CategoryId == categoryId);
        }
        if (query.Search is { Length: > 0 } search)
        {
            var pattern = "%" + EscapeLike(search) + "%";
            filtered = filtered.Where(r => r.Transaction.Description != null && EF.Functions.ILike(r.Transaction.Description, pattern, LikeEscape));
        }

        var totalCount = await filtered.CountAsync(cancellationToken);
        var items = await filtered
            .OrderByDescending(r => r.Transaction.OccurredOn)
            .ThenByDescending(r => r.Transaction.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(r => new TransactionResponse(
                r.Transaction.Id,
                r.Transaction.Type,
                r.Transaction.Amount,
                r.Transaction.OccurredOn,
                r.Transaction.CategoryId,
                r.Category.Name,
                r.Category.Color,
                r.Category.Icon,
                r.Category.ArchivedAt != null,
                r.Transaction.Description,
                r.Transaction.CreatedAt,
                r.Transaction.UpdatedAt))
            .ToListAsync(cancellationToken);
        return (items, totalCount);
    }

    public void Add(TransactionEntity transaction) => Transactions.Add(transaction);

    public void Remove(TransactionEntity transaction) => Transactions.Remove(transaction);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    private static string EscapeLike(string text)
        => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}
