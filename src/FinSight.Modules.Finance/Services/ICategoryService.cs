using FinSight.Modules.Finance.Dtos;

namespace FinSight.Modules.Finance.Services;

public interface ICategoryService
{
    Task<IReadOnlyList<CategoryResponse>> ListAsync(long userId, CategoryListQuery query, CancellationToken cancellationToken = default);

    Task<CategoryResponse> GetAsync(long userId, long categoryId, CancellationToken cancellationToken = default);

    Task<CategoryResponse?> FindAsync(long userId, long categoryId, CancellationToken cancellationToken = default);

    Task<CategoryResponse> CreateAsync(long userId, NewCategory category, CancellationToken cancellationToken = default);

    Task<CategoryResponse> UpdateAsync(long userId, long categoryId, CategoryUpdate update, CancellationToken cancellationToken = default);

    Task ArchiveAsync(long userId, long categoryId, CancellationToken cancellationToken = default);

    Task UnarchiveAsync(long userId, long categoryId, CancellationToken cancellationToken = default);

    Task DeleteAsync(long userId, long categoryId, CancellationToken cancellationToken = default);
}
