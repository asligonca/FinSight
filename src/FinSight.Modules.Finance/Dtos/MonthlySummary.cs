namespace FinSight.Modules.Finance.Dtos;

public sealed record MonthlySummary(
    string Month,
    decimal Income,
    decimal Expense,
    decimal Balance,
    int TransactionCount,
    IReadOnlyList<CategorySummary> ByCategory,
    PreviousMonthTotals PreviousMonth);
