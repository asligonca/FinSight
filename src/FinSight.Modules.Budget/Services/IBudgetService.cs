using FinSight.Modules.Budget.Dtos;
using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Budget.Services;

public interface IBudgetService
{
    Task<BudgetMonth> GetMonthAsync(long userId, YearMonth month, CancellationToken cancellationToken = default);

    Task<BudgetItem> GetAsync(long userId, long budgetId, CancellationToken cancellationToken = default);

    Task<BudgetItem> CreateAsync(long userId, NewBudget budget, CancellationToken cancellationToken = default);

    Task<BudgetItem> ChangeAmountAsync(long userId, long budgetId, decimal amount, CancellationToken cancellationToken = default);

    Task<BudgetCopyResult> CopyAsync(long userId, BudgetCopy copy, CancellationToken cancellationToken = default);

    Task DeleteAsync(long userId, long budgetId, CancellationToken cancellationToken = default);
}
