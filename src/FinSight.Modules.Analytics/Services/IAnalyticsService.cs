using FinSight.Modules.Analytics.Dtos;
using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Analytics.Services;

public interface IAnalyticsService
{
    Task<AnalyticsOverview> GetOverviewAsync(long userId, AnalyticsQuery query, CancellationToken cancellationToken = default);

    Task<HealthScore> GetHealthAsync(long userId, YearMonth month, CancellationToken cancellationToken = default);
}
