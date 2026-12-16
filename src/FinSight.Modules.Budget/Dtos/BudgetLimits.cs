namespace FinSight.Modules.Budget.Dtos;

public static class BudgetLimits
{
    public const decimal MaxAmount = 999_999_999_999.99m;

    public const decimal WarningPercent = 80m;

    public const int ForecastHistoryMonths = 6;

    public const decimal SuggestionStep = 10m;
}
