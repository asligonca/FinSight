using FinSight.Modules.Budget.Dtos;
using FinSight.Modules.Budget.Exceptions;
using FinSight.Modules.Budget.Repositories;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.Modules.Finance.Services;
using FinSight.SharedKernel.Persistence;
using FinSight.SharedKernel.Text;
using Microsoft.EntityFrameworkCore;
using BudgetEntity = FinSight.Modules.Budget.Entities.Budget;

namespace FinSight.Modules.Budget.Services;

internal sealed class BudgetService(
    IBudgetRepository budgets,
    ICategoryService categoryService,
    ITransactionService transactionService,
    IUnitOfWork unitOfWork) : IBudgetService
{
    internal const string MonthCategoryUniqueConstraint = "uk_budgets_user_month_category";
    internal const string CategoryForeignKey = "fk_budgets_category";
    internal const string CategoryActiveTrigger = "trg_budgets_category_active";
    internal const string CategoryNotFound = "Category not found";
    internal const string SameMonth = "Months must be different";

    public async Task<BudgetMonth> GetMonthAsync(long userId, YearMonth month, CancellationToken cancellationToken = default)
    {
        var list = await budgets.ListAsync(userId, month.FirstDay, cancellationToken);
        var categories = await ExpenseCategoriesAsync(userId, cancellationToken);
        var expenses = await ExpensesAsync(userId, month, cancellationToken);
        var spentByCategory = expenses.ToDictionary(e => e.CategoryId, e => e.Total);

        var items = list
            .Where(b => categories.ContainsKey(b.CategoryId))
            .Select(b => ToItem(b, categories[b.CategoryId], spentByCategory.GetValueOrDefault(b.CategoryId)))
            .OrderByDescending(i => i.UsedPercent)
            .ThenByDescending(i => i.Amount)
            .ThenBy(i => i.Id)
            .ToList();

        var budgeted = items.Select(i => i.CategoryId).ToHashSet();
        var unbudgeted = expenses
            .Where(e => !budgeted.Contains(e.CategoryId))
            .Select(e => new UnbudgetedCategory(e.CategoryId, e.Name, e.Color, e.Icon, e.Total))
            .ToList();

        var totalBudget = items.Sum(i => i.Amount);
        var totalSpent = items.Sum(i => i.Spent);
        return new BudgetMonth(
            month.ToString(),
            totalBudget,
            totalSpent,
            totalBudget - totalSpent,
            unbudgeted.Sum(u => u.Spent),
            items,
            unbudgeted);
    }

    public async Task<BudgetItem> GetAsync(long userId, long budgetId, CancellationToken cancellationToken = default)
    {
        var entity = await RequireAsync(userId, budgetId, cancellationToken);
        var category = await categoryService.GetAsync(userId, entity.CategoryId, cancellationToken);
        return await ToItemAsync(userId, entity, category, cancellationToken);
    }

    public Task<BudgetItem> CreateAsync(long userId, NewBudget budget, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var category = await categoryService.FindAsync(userId, budget.CategoryId, ct)
                           ?? throw BudgetValidationException.For("categoryId", CategoryNotFound);
            if (category.Type != CategoryType.EXPENSE)
            {
                throw new BudgetCategoryNotExpenseException(category.Id);
            }
            if (category.Archived)
            {
                throw new CategoryArchivedException(category.Id);
            }

            var entity = BudgetEntity.Create(userId, category.Id, budget.Month, budget.Amount);
            budgets.Add(entity);
            await SaveAsync(category.Id, ct);
            return await ToItemAsync(userId, entity, category, ct);
        }, cancellationToken);

    public Task<BudgetItem> ChangeAmountAsync(long userId, long budgetId, decimal amount, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var entity = await RequireAsync(userId, budgetId, ct);
            entity.ChangeAmount(amount);
            await SaveAsync(entity.CategoryId, ct);
            var category = await categoryService.GetAsync(userId, entity.CategoryId, ct);
            return await ToItemAsync(userId, entity, category, ct);
        }, cancellationToken);

    public Task<BudgetCopyResult> CopyAsync(long userId, BudgetCopy copy, CancellationToken cancellationToken = default)
    {
        if (copy.From == copy.To)
        {
            throw BudgetValidationException.For("to", SameMonth);
        }
        return unitOfWork.ExecuteAsync(async ct =>
        {
            var source = await budgets.ListAsync(userId, copy.From.FirstDay, ct);
            var existing = (await budgets.ListAsync(userId, copy.To.FirstDay, ct)).Select(b => b.CategoryId).ToHashSet();
            var categories = await ExpenseCategoriesAsync(userId, ct);

            var copied = 0;
            foreach (var budget in source)
            {
                if (existing.Contains(budget.CategoryId)
                    || !categories.TryGetValue(budget.CategoryId, out var category)
                    || category.Archived)
                {
                    continue;
                }
                budgets.Add(BudgetEntity.Create(userId, budget.CategoryId, copy.To, budget.Amount));
                await SaveAsync(budget.CategoryId, ct);
                copied++;
            }
            return new BudgetCopyResult(copied, source.Count - copied);
        }, cancellationToken);
    }

    public Task DeleteAsync(long userId, long budgetId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            budgets.Remove(await RequireAsync(userId, budgetId, ct));
            await budgets.SaveChangesAsync(ct);
        }, cancellationToken);

    private async Task<Dictionary<long, CategoryResponse>> ExpenseCategoriesAsync(long userId, CancellationToken ct)
        => (await categoryService.ListAsync(userId, new CategoryListQuery(CategoryType.EXPENSE, IncludeArchived: true), ct))
            .ToDictionary(c => c.Id);

    private async Task<List<CategorySummary>> ExpensesAsync(long userId, YearMonth month, CancellationToken ct)
        => (await transactionService.GetMonthlySummaryAsync(userId, month.Year, month.Month, ct)).ByCategory
            .Where(c => c.Type == CategoryType.EXPENSE)
            .ToList();

    private async Task<BudgetEntity> RequireAsync(long userId, long budgetId, CancellationToken ct)
        => await budgets.FindAsync(userId, budgetId, ct) ?? throw new BudgetNotFoundException(budgetId);

    private async Task SaveAsync(long categoryId, CancellationToken ct)
    {
        try
        {
            await budgets.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (PostgresErrors.IsUniqueViolation(e, MonthCategoryUniqueConstraint))
        {
            throw new BudgetExistsException();
        }
        catch (DbUpdateException e) when (PostgresErrors.IsForeignKeyViolation(e, CategoryForeignKey))
        {
            throw BudgetValidationException.For("categoryId", CategoryNotFound);
        }
        catch (DbUpdateException e) when (PostgresErrors.IsCheckViolation(e, CategoryActiveTrigger))
        {
            throw new CategoryArchivedException(categoryId);
        }
    }

    private async Task<BudgetItem> ToItemAsync(long userId, BudgetEntity budget, CategoryResponse category, CancellationToken ct)
    {
        var expenses = await ExpensesAsync(userId, YearMonth.Of(budget.Month), ct);
        return ToItem(budget, category, expenses.FirstOrDefault(e => e.CategoryId == budget.CategoryId)?.Total ?? 0m);
    }

    private static BudgetItem ToItem(BudgetEntity budget, CategoryResponse category, decimal spent)
        => new(
            budget.Id,
            YearMonth.Of(budget.Month).ToString(),
            category.Id,
            category.Name,
            category.Color,
            category.Icon,
            category.Archived,
            budget.Amount,
            spent,
            budget.Amount - spent,
            decimal.Round(spent * 100m / budget.Amount, 1, MidpointRounding.AwayFromZero),
            StatusOf(budget.Amount, spent));

    internal static BudgetStatus StatusOf(decimal amount, decimal spent)
    {
        if (spent > amount)
        {
            return BudgetStatus.EXCEEDED;
        }
        return spent * 100m >= amount * BudgetLimits.WarningPercent ? BudgetStatus.WARNING : BudgetStatus.OK;
    }
}
