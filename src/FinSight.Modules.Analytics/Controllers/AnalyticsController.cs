using FinSight.Modules.Analytics.Dtos;
using FinSight.Modules.Analytics.Services;
using FinSight.SharedKernel.Security;
using Microsoft.AspNetCore.Mvc;

namespace FinSight.Modules.Analytics.Controllers;

[ApiController]
[Route("api/analytics")]
public sealed class AnalyticsController(IAnalyticsService analyticsService, AnalyticsRequestParser parser, ICurrentUser currentUser) : ControllerBase
{
    [AcceptVerbs("GET", "HEAD", Route = "overview")]
    public async Task<ActionResult<AnalyticsOverview>> Overview([FromQuery] string? to, [FromQuery] string? months, CancellationToken cancellationToken)
        => await analyticsService.GetOverviewAsync(currentUser.UserId, parser.ParseOverview(to, months), cancellationToken);

    [AcceptVerbs("GET", "HEAD", Route = "health")]
    public async Task<ActionResult<HealthScore>> Health([FromQuery] string? month, CancellationToken cancellationToken)
        => await analyticsService.GetHealthAsync(currentUser.UserId, parser.ParseHealth(month), cancellationToken);
}
