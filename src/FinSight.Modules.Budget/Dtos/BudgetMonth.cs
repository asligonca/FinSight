namespace FinSight.Modules.Budget.Dtos;

public sealed record BudgetMonth(
    string Month,
    decimal TotalBudget,
    decimal TotalSpent,
    decimal Remaining,
    decimal UnbudgetedSpent,
    IReadOnlyList<BudgetItem> Items,
    IReadOnlyList<UnbudgetedCategory> Unbudgeted);
