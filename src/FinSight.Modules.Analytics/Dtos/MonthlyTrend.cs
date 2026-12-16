namespace FinSight.Modules.Analytics.Dtos;

public sealed record MonthlyTrend(
    string Month,
    decimal Income,
    decimal Expense,
    decimal Balance,
    decimal? SavingsRate,
    int TransactionCount);
