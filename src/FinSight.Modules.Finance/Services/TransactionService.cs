using System.Globalization;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.Modules.Finance.Repositories;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using TransactionEntity = FinSight.Modules.Finance.Entities.Transaction;

namespace FinSight.Modules.Finance.Services;

internal sealed class TransactionService(ITransactionRepository transactions, ICategoryService categoryService, ICardService cardService, IUnitOfWork unitOfWork) : ITransactionService
{
    internal const string CardForeignKey = "fk_transactions_card";
    internal const string CardNotFound = "Card not found";

    internal const string CategoryForeignKey = "fk_transactions_category";
    internal const string CategoryActiveTrigger = "trg_transactions_category_active";
    internal const string CategoryNotFound = "Category not found";

    private static readonly StringComparer TurkishOrder = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true);

    public async Task<TransactionPage> ListAsync(long userId, TransactionListQuery query, CancellationToken cancellationToken = default)
    {
        var (items, totalCount) = await transactions.ListAsync(userId, query, cancellationToken);
        return new TransactionPage(items, query.Page, query.PageSize, totalCount);
    }

    public async Task<TransactionResponse> GetAsync(long userId, long transactionId, CancellationToken cancellationToken = default)
        => await transactions.FindDetailAsync(userId, transactionId, cancellationToken) ?? throw new TransactionNotFoundException(transactionId);

    public async Task<MonthlySummary> GetMonthlySummaryAsync(long userId, int year, int month, CancellationToken cancellationToken = default)
    {
        var first = new DateOnly(year, month, 1);
        var last = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        var previousFirst = first.AddMonths(-1);
        var previousLast = first.AddDays(-1);

        var totals = await transactions.GetCategoryTotalsAsync(userId, first, last, cancellationToken);
        var previous = await transactions.GetTotalsAsync(userId, previousFirst, previousLast, cancellationToken);

        var ordered = totals
            .OrderBy(t => t.Type)
            .ThenByDescending(t => t.Total)
            .ThenBy(t => t.Name, TurkishOrder)
            .ThenBy(t => t.CategoryId)
            .ToList();

        var byCategory = new List<CategorySummary>(ordered.Count);
        foreach (var group in ordered.GroupBy(t => t.Type))
        {
            var rows = group.ToList();
            var shares = ShareCalculator.Percentages(rows.Select(r => r.Total).ToList());
            for (var i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                byCategory.Add(new CategorySummary(r.CategoryId, r.Name, r.Color, r.Icon, r.Type, r.Total, r.Count, shares[i]));
            }
        }

        var income = totals.Where(t => t.Type == CategoryType.INCOME).Sum(t => t.Total);
        var expense = totals.Where(t => t.Type == CategoryType.EXPENSE).Sum(t => t.Total);
        return new MonthlySummary(
            first.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            income,
            expense,
            income - expense,
            totals.Sum(t => t.Count),
            byCategory,
            previous);
    }

    public Task<TransactionResponse> CreateAsync(long userId, NewTransaction transaction, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var category = await RequireCategoryAsync(userId, transaction.CategoryId, ct);
            RequireNotArchived(category);
            RequireSameType(category, transaction.Type);

            var card = await RequireCardAsync(userId, transaction.CardId, ct);

            var entity = TransactionEntity.Create(userId, category.Id, transaction.Type, transaction.Amount, transaction.OccurredOn, transaction.Description);
            entity.AssignCard(card?.Id);
            transactions.Add(entity);
            await SaveAsync(category.Id, ct);
            return ToResponse(entity, category, card);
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
            var card = await RequireCardAsync(userId, update.CardId is null ? entity.CardId : update.CardId.Value, ct);

            entity.MoveTo(categoryId, type);
            entity.AssignCard(card?.Id);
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

            await SaveAsync(categoryId, ct);
            return ToResponse(entity, category, card);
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

    private async Task<CardResponse?> RequireCardAsync(long userId, long? cardId, CancellationToken ct)
    {
        if (cardId is not { } id)
        {
            return null;
        }
        return await cardService.FindAsync(userId, id, ct) ?? throw TransactionValidationException.For("cardId", CardNotFound);
    }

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

    private async Task SaveAsync(long categoryId, CancellationToken ct)
    {
        try
        {
            await transactions.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (PostgresErrors.IsForeignKeyViolation(e, CategoryForeignKey))
        {
            throw TransactionValidationException.For("categoryId", CategoryNotFound);
        }
        catch (DbUpdateException e) when (PostgresErrors.IsCheckViolation(e, CategoryActiveTrigger))
        {
            throw new CategoryArchivedException(categoryId);
        }
        catch (DbUpdateException e) when (PostgresErrors.IsForeignKeyViolation(e, CardForeignKey))
        {
            throw TransactionValidationException.For("cardId", CardNotFound);
        }
    }

    private static TransactionResponse ToResponse(TransactionEntity t, CategoryResponse c, CardResponse? card)
        => new(t.Id, t.Type, t.Amount, t.OccurredOn, t.CategoryId, c.Name, c.Color, c.Icon, c.Archived, t.Description, t.Source, t.CreatedAt, t.UpdatedAt, card?.Id, card?.Name, card?.Color);
}
