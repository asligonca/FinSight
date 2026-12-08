using FinSight.SharedKernel.Configuration;
using FinSight.SharedKernel.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinSight.Modules.Auth.Jobs;

// Java @Scheduled(cron = "${finsight.refresh-token.cleanup-cron}"): REFRESH_TOKEN_CLEANUP_CRON, varsayılan "0 30 3 * * *", "-" = kapalı.
// Servisler scoped (DbContext) olduğundan her çalışmada yeni kapsam açılır.
internal sealed class RefreshTokenCleanupBackgroundService(
    IServiceScopeFactory scopeFactory,
    RefreshTokenOptions options,
    TimeProvider timeProvider,
    ILogger<RefreshTokenCleanupBackgroundService> logger)
    : CronBackgroundService(options.CleanupCron, timeProvider, logger)
{
    protected override async Task RunScheduledAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RefreshTokenCleanupJob>().PurgeExpiredTokensAsync(cancellationToken);
    }
}
