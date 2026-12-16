namespace FinSight.Modules.Budget.Dtos;

public sealed record CategoryForecast(
    long CategoryId,
    string CategoryName,
    string CategoryColor,
    string CategoryIcon,
    decimal Forecast,
    decimal SuggestedBudget);
