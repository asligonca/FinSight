namespace FinSight.Modules.Budget.Dtos;

public sealed record UnbudgetedCategory(
    long CategoryId,
    string CategoryName,
    string CategoryColor,
    string CategoryIcon,
    decimal Spent);
