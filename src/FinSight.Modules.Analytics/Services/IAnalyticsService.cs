using FinSight.Modules.Analytics.Dtos;

namespace FinSight.Modules.Analytics.Services;

public interface IAnalyticsService
{
    Task<AnalyticsOverview> GetOverviewAsync(long userId, AnalyticsQuery query, CancellationToken cancellationToken = default);
}
