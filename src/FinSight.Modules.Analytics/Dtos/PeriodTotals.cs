namespace FinSight.Modules.Analytics.Dtos;

public sealed record PeriodTotals(
    decimal Income,
    decimal Expense,
    decimal Balance,
    decimal? SavingsRate);
