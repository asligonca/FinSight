using FinSight.Modules.Budget.Dtos;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Services;
using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Budget.Services;

internal sealed class ForecastService(
    ICategoryService categoryService,
    ITransactionService transactionService,
    TimeProvider timeProvider) : IForecastService
{
    public async Task<BudgetForecast> GetForecastAsync(long userId, YearMonth month, CancellationToken cancellationToken = default)
    {
        var current = YearMonth.Of(timeProvider.GetUtcNow());
        var end = month < current ? month : current;

        var history = new List<MonthlySummary>();
        for (var i = BudgetLimits.ForecastHistoryMonths; i >= 1; i--)
        {
            var past = end.AddMonths(-i);
            var summary = await transactionService.GetMonthlySummaryAsync(userId, past.Year, past.Month, cancellationToken);
            if (summary.TransactionCount > 0)
            {
                history.Add(summary);
            }
        }

        var active = await categoryService.ListAsync(userId, new CategoryListQuery(CategoryType.EXPENSE), cancellationToken);
        var forecasts = active
            .Select(c => Forecast(c, history))
            .Where(f => f.Forecast > 0)
            .OrderByDescending(f => f.Forecast)
            .ThenBy(f => f.CategoryId)
            .ToList();

        return new BudgetForecast(month.ToString(), history.Select(h => h.Month).ToList(), forecasts.Sum(f => f.Forecast), forecasts);
    }

    private static CategoryForecast Forecast(CategoryResponse category, List<MonthlySummary> history)
    {
        var totals = history.Select(h => h.ByCategory.FirstOrDefault(c => c.CategoryId == category.Id)?.Total ?? 0m).ToList();
        var forecast = ForecastCalculator.WeightedAverage(totals);
        return new CategoryForecast(category.Id, category.Name, category.Color, category.Icon, forecast, ForecastCalculator.Suggest(forecast));
    }
}
