using FinSight.Modules.User.Services;
using Microsoft.Extensions.Logging;

namespace FinSight.Modules.User.Jobs;

internal sealed class AccountPurgeJob(
    IUserService userService,
    AccountDeletionPolicy deletionPolicy,
    TimeProvider timeProvider,
    ILogger<AccountPurgeJob> logger)
{
    public async Task PurgeExpiredAccountsAsync(CancellationToken cancellationToken = default)
    {
        var cutoff = deletionPolicy.PurgeCutoff(timeProvider.GetUtcNow());
        var purged = await userService.PurgeDeletedBeforeAsync(cutoff, cancellationToken);
        if (purged > 0)
        {
            logger.LogInformation("Süresi dolan {Count} hesap kalıcı silindi", purged);
        }

        var unverified = await userService.PurgeUnverifiedBeforeAsync(deletionPolicy.UnverifiedCutoff(timeProvider.GetUtcNow()), cancellationToken);
        if (unverified > 0)
        {
            logger.LogInformation("E-postasını doğrulamayan {Count} hesap silindi", unverified);
        }
    }
}
