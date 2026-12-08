using FinSight.Modules.User.Services;
using Microsoft.Extensions.Logging;

namespace FinSight.Modules.User.Jobs;

// Silme isteği üzerinden bekleme süresi geçen hesapları kalıcı siler. Tek SQL, tekrar çalışması zararsız (idempotent).
// Zamanlama AccountPurgeBackgroundService'te; bu sınıf yalnızca iş gövdesidir (test edilebilir).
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
    }
}
