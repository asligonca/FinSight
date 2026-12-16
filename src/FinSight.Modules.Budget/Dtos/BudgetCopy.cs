using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Budget.Dtos;

public sealed record BudgetCopy(YearMonth From, YearMonth To);
