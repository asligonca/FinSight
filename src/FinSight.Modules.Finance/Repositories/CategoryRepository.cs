using FinSight.Modules.Finance.Dtos;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using CategoryEntity = FinSight.Modules.Finance.Entities.Category;

namespace FinSight.Modules.Finance.Repositories;

internal sealed class CategoryRepository(FinSightDbContext db) : ICategoryRepository
{
    private DbSet<CategoryEntity> Categories => db.Set<CategoryEntity>();

    public Task<CategoryEntity?> FindAsync(long userId, long id, CancellationToken cancellationToken)
        => Categories.FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId, cancellationToken);

    public Task<List<CategoryEntity>> ListAsync(long userId, CategoryType? type, bool includeArchived, CancellationToken cancellationToken)
    {
        var query = Categories.AsNoTracking().Where(c => c.UserId == userId);
        if (type is { } t)
        {
            query = query.Where(c => c.Type == t);
        }
        if (!includeArchived)
        {
            query = query.Where(c => c.ArchivedAt == null);
        }
        return query.ToListAsync(cancellationToken);
    }

    public Task<bool> AnyAsync(long userId, CancellationToken cancellationToken)
        => Categories.AnyAsync(c => c.UserId == userId, cancellationToken);

    public void Add(CategoryEntity category) => Categories.Add(category);

    public void Remove(CategoryEntity category) => Categories.Remove(category);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
