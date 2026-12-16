namespace FinSight.Modules.Budget.Dtos;

public sealed record BudgetItem(
    long Id,
    string Month,
    long CategoryId,
    string CategoryName,
    string CategoryColor,
    string CategoryIcon,
    bool CategoryArchived,
    decimal Amount,
    decimal Spent,
    decimal Remaining,
    decimal UsedPercent,
    BudgetStatus Status);
