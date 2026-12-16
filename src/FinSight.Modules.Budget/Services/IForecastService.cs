using FinSight.Modules.Budget.Dtos;
using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Budget.Services;

public interface IForecastService
{
    Task<BudgetForecast> GetForecastAsync(long userId, YearMonth month, CancellationToken cancellationToken = default);
}
