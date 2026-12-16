using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using BudgetEntity = FinSight.Modules.Budget.Entities.Budget;

namespace FinSight.Modules.Budget.Repositories;

internal sealed class BudgetRepository(FinSightDbContext db) : IBudgetRepository
{
    private DbSet<BudgetEntity> Budgets => db.Set<BudgetEntity>();

    public Task<BudgetEntity?> FindAsync(long userId, long id, CancellationToken cancellationToken)
        => Budgets.FirstOrDefaultAsync(b => b.Id == id && b.UserId == userId, cancellationToken);

    public Task<List<BudgetEntity>> ListAsync(long userId, DateOnly month, CancellationToken cancellationToken)
        => Budgets.AsNoTracking().Where(b => b.UserId == userId && b.Month == month).ToListAsync(cancellationToken);

    public void Add(BudgetEntity budget) => Budgets.Add(budget);

    public void Remove(BudgetEntity budget) => Budgets.Remove(budget);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
