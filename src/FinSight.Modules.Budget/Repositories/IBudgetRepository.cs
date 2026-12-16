using BudgetEntity = FinSight.Modules.Budget.Entities.Budget;

namespace FinSight.Modules.Budget.Repositories;

internal interface IBudgetRepository
{
    Task<BudgetEntity?> FindAsync(long userId, long id, CancellationToken cancellationToken);

    Task<List<BudgetEntity>> ListAsync(long userId, DateOnly month, CancellationToken cancellationToken);

    void Add(BudgetEntity budget);

    void Remove(BudgetEntity budget);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
