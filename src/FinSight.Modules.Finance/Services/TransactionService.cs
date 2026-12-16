using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.Modules.Finance.Repositories;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using TransactionEntity = FinSight.Modules.Finance.Entities.Transaction;

namespace FinSight.Modules.Finance.Services;

internal sealed class TransactionService(ITransactionRepository transactions, ICategoryService categoryService, IUnitOfWork unitOfWork) : ITransactionService
{
    internal const string CategoryForeignKey = "fk_transactions_category";
    internal const string CategoryNotFound = "Category not found";

    public async Task<TransactionPage> ListAsync(long userId, TransactionListQuery query, CancellationToken cancellationToken = default)
    {
        var (items, totalCount) = await transactions.ListAsync(userId, query, cancellationToken);
        return new TransactionPage(items, query.Page, query.PageSize, totalCount);
    }

    public async Task<TransactionResponse> GetAsync(long userId, long transactionId, CancellationToken cancellationToken = default)
        => await transactions.FindDetailAsync(userId, transactionId, cancellationToken) ?? throw new TransactionNotFoundException(transactionId);

    public Task<TransactionResponse> CreateAsync(long userId, NewTransaction transaction, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var category = await RequireCategoryAsync(userId, transaction.CategoryId, ct);
            RequireNotArchived(category);
            RequireSameType(category, transaction.Type);

            var entity = TransactionEntity.Create(userId, category.Id, transaction.Type, transaction.Amount, transaction.OccurredOn, transaction.Description);
            transactions.Add(entity);
            await SaveAsync(ct);
            return ToResponse(entity, category);
        }, cancellationToken);

    public Task<TransactionResponse> UpdateAsync(long userId, long transactionId, TransactionUpdate update, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var entity = await transactions.FindAsync(userId, transactionId, ct) ?? throw new TransactionNotFoundException(transactionId);
            var categoryId = update.CategoryId?.Value ?? entity.CategoryId;
            var type = update.Type?.Value ?? entity.Type;

            var category = await RequireCategoryAsync(userId, categoryId, ct);
            if (categoryId != entity.CategoryId)
            {
                RequireNotArchived(category);
            }
            RequireSameType(category, type);

            entity.MoveTo(categoryId, type);
            if (update.Amount is not null)
            {
                entity.ChangeAmount(update.Amount.Value);
            }
            if (update.OccurredOn is not null)
            {
                entity.ChangeDate(update.OccurredOn.Value);
            }
            if (update.Description is not null)
            {
                entity.ChangeDescription(update.Description.Value);
            }

            await SaveAsync(ct);
            return ToResponse(entity, category);
        }, cancellationToken);

    public Task DeleteAsync(long userId, long transactionId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var entity = await transactions.FindAsync(userId, transactionId, ct) ?? throw new TransactionNotFoundException(transactionId);
            transactions.Remove(entity);
            await transactions.SaveChangesAsync(ct);
        }, cancellationToken);

    private async Task<CategoryResponse> RequireCategoryAsync(long userId, long categoryId, CancellationToken ct)
        => await categoryService.FindAsync(userId, categoryId, ct) ?? throw TransactionValidationException.For("categoryId", CategoryNotFound);

    private static void RequireNotArchived(CategoryResponse category)
    {
        if (category.Archived)
        {
            throw new CategoryArchivedException(category.Id);
        }
    }

    private static void RequireSameType(CategoryResponse category, CategoryType type)
    {
        if (category.Type != type)
        {
            throw new CategoryTypeMismatchException(category.Id);
        }
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await transactions.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (PostgresErrors.IsForeignKeyViolation(e, CategoryForeignKey))
        {
            throw TransactionValidationException.For("categoryId", CategoryNotFound);
        }
    }

    private static TransactionResponse ToResponse(TransactionEntity t, CategoryResponse c)
        => new(t.Id, t.Type, t.Amount, t.OccurredOn, t.CategoryId, c.Name, c.Color, c.Icon, c.Archived, t.Description, t.CreatedAt, t.UpdatedAt);
}
