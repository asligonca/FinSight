using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Budget.Dtos;

public sealed record NewBudget(YearMonth Month, long CategoryId, decimal Amount);
