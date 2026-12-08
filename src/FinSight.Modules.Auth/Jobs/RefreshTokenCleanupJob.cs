using FinSight.Modules.Auth.Services;
using Microsoft.Extensions.Logging;

namespace FinSight.Modules.Auth.Jobs;

// Her refresh'te yeni satır oluşur; süresi dolanlar günlük silinir. Tek SQL, tekrar çalışması zararsız (idempotent).
// Zamanlama RefreshTokenCleanupBackgroundService'te; bu sınıf yalnızca iş gövdesidir (test edilebilir).
internal sealed class RefreshTokenCleanupJob(IRefreshTokenService refreshTokenService, ILogger<RefreshTokenCleanupJob> logger)
{
    public async Task PurgeExpiredTokensAsync(CancellationToken cancellationToken = default)
    {
        var purged = await refreshTokenService.PurgeExpiredAsync(cancellationToken);
        if (purged > 0)
        {
            logger.LogInformation("Süresi dolan {Count} refresh token silindi", purged);
        }
    }
}
