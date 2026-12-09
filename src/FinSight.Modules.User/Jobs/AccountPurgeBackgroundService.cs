using FinSight.SharedKernel.Configuration;
using FinSight.SharedKernel.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinSight.Modules.User.Jobs;

internal sealed class AccountPurgeBackgroundService(
    IServiceScopeFactory scopeFactory,
    AccountOptions options,
    TimeProvider timeProvider,
    ILogger<AccountPurgeBackgroundService> logger)
    : CronBackgroundService(options.PurgeCron, timeProvider, logger)
{
    protected override async Task RunScheduledAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AccountPurgeJob>().PurgeExpiredAccountsAsync(cancellationToken);
    }
}
