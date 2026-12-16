using FinSight.Modules.Finance.Dtos;
using CategoryEntity = FinSight.Modules.Finance.Entities.Category;

namespace FinSight.Modules.Finance.Repositories;

internal interface ICategoryRepository
{
    Task<CategoryEntity?> FindAsync(long userId, long id, CancellationToken cancellationToken);

    Task<List<CategoryEntity>> ListAsync(long userId, CategoryType? type, bool includeArchived, CancellationToken cancellationToken);

    Task<bool> AnyAsync(long userId, CancellationToken cancellationToken);

    void Add(CategoryEntity category);

    void Remove(CategoryEntity category);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
