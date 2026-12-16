using System.Globalization;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.Modules.Finance.Repositories;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using CategoryEntity = FinSight.Modules.Finance.Entities.Category;

namespace FinSight.Modules.Finance.Services;

internal sealed class CategoryService(ICategoryRepository categories, IUnitOfWork unitOfWork, TimeProvider timeProvider) : ICategoryService
{
    internal const string NameUniqueConstraint = "uk_categories_user_type_name";
    internal const string TransactionCategoryForeignKey = "fk_transactions_category";

    private static readonly StringComparer TurkishOrder = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true);

    public async Task<IReadOnlyList<CategoryResponse>> ListAsync(long userId, CategoryListQuery query, CancellationToken cancellationToken = default)
    {
        await EnsureDefaultsAsync(userId, cancellationToken);
        return Sorted(await categories.ListAsync(userId, query.Type, query.IncludeArchived, cancellationToken));
    }

    public async Task<CategoryResponse> GetAsync(long userId, long categoryId, CancellationToken cancellationToken = default)
        => ToResponse(await RequireAsync(userId, categoryId, cancellationToken));

    public async Task<CategoryResponse?> FindAsync(long userId, long categoryId, CancellationToken cancellationToken = default)
        => await categories.FindAsync(userId, categoryId, cancellationToken) is { } category ? ToResponse(category) : null;

    public Task<CategoryResponse> CreateAsync(long userId, NewCategory category, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var entity = CategoryEntity.Create(userId, category.Name, category.Type, category.Color, category.Icon);
            categories.Add(entity);
            await SaveAsync(entity.Name, ct);
            return ToResponse(entity);
        }, cancellationToken);

    public Task<CategoryResponse> UpdateAsync(long userId, long categoryId, CategoryUpdate update, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var entity = await RequireAsync(userId, categoryId, ct);

            if (update.Name is not null)
            {
                entity.Rename(update.Name.Value);
            }
            if (update.Color is not null)
            {
                entity.ChangeColor(update.Color.Value);
            }
            if (update.Icon is not null)
            {
                entity.ChangeIcon(update.Icon.Value);
            }

            await SaveAsync(entity.Name, ct);
            return ToResponse(entity);
        }, cancellationToken);

    public Task ArchiveAsync(long userId, long categoryId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var entity = await RequireAsync(userId, categoryId, ct);
            entity.Archive(timeProvider.GetUtcNow());
            await categories.SaveChangesAsync(ct);
        }, cancellationToken);

    public Task UnarchiveAsync(long userId, long categoryId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var entity = await RequireAsync(userId, categoryId, ct);
            entity.Unarchive();
            await SaveAsync(entity.Name, ct);
        }, cancellationToken);

    public Task DeleteAsync(long userId, long categoryId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var entity = await RequireAsync(userId, categoryId, ct);
            categories.Remove(entity);
            try
            {
                await categories.SaveChangesAsync(ct);
            }
            catch (DbUpdateException e) when (PostgresErrors.IsForeignKeyViolation(e, TransactionCategoryForeignKey))
            {
                throw new CategoryInUseException(categoryId);
            }
        }, cancellationToken);

    private async Task EnsureDefaultsAsync(long userId, CancellationToken cancellationToken)
    {
        if (await categories.AnyAsync(userId, cancellationToken))
        {
            return;
        }
        try
        {
            await SeedOnceAsync(userId, cancellationToken);
        }
        catch (CategoryNameTakenException) when (!unitOfWork.InTransaction)
        {
            await SeedOnceAsync(userId, cancellationToken);
        }
    }

    private Task SeedOnceAsync(long userId, CancellationToken cancellationToken)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            if (await categories.AnyAsync(userId, ct))
            {
                return;
            }
            foreach (var category in DefaultCategories.All)
            {
                categories.Add(CategoryEntity.Create(userId, category.Name, category.Type, category.Color, category.Icon));
            }
            await SaveAsync("default categories", ct);
        }, cancellationToken);

    private async Task SaveAsync(string name, CancellationToken ct)
    {
        try
        {
            await categories.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (PostgresErrors.IsUniqueViolation(e, NameUniqueConstraint))
        {
            throw new CategoryNameTakenException(name);
        }
    }

    private async Task<CategoryEntity> RequireAsync(long userId, long categoryId, CancellationToken ct)
        => await categories.FindAsync(userId, categoryId, ct) ?? throw new CategoryNotFoundException(categoryId);

    private static IReadOnlyList<CategoryResponse> Sorted(IEnumerable<CategoryEntity> list)
        => [.. list
            .OrderBy(c => c.Type)
            .ThenBy(c => c.IsArchived)
            .ThenBy(c => c.Name, TurkishOrder)
            .ThenBy(c => c.Id)
            .Select(ToResponse)];

    private static CategoryResponse ToResponse(CategoryEntity c)
        => new(c.Id, c.Name, c.Type, c.Color, c.Icon, c.IsArchived, c.CreatedAt);
}
