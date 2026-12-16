namespace FinSight.Modules.Budget.Dtos;

public sealed record BudgetForecast(
    string Month,
    IReadOnlyList<string> BasedOnMonths,
    decimal Total,
    IReadOnlyList<CategoryForecast> Categories);
