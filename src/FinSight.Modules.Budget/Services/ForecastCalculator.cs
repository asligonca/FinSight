using FinSight.Modules.Budget.Dtos;

namespace FinSight.Modules.Budget.Services;

internal static class ForecastCalculator
{
    public static decimal WeightedAverage(IReadOnlyList<decimal> oldestToNewest)
    {
        if (oldestToNewest.Count == 0)
        {
            return 0m;
        }
        var sum = 0m;
        var weights = 0;
        for (var i = 0; i < oldestToNewest.Count; i++)
        {
            sum += oldestToNewest[i] * (i + 1);
            weights += i + 1;
        }
        return decimal.Round(sum / weights, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal Suggest(decimal forecast)
        => Math.Min(decimal.Ceiling(forecast / BudgetLimits.SuggestionStep) * BudgetLimits.SuggestionStep, BudgetLimits.MaxAmount);
}
