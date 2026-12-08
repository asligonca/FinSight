using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;
using FinSight.Modules.Auth.Repositories;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Configuration;
using FinSight.SharedKernel.Persistence;
using FinSight.SharedKernel.Text;
using Microsoft.Extensions.Logging;

namespace FinSight.Modules.Auth.Services;

internal sealed class RefreshTokenService(
    IRefreshTokenRepository repository,
    IVerificationTokenGenerator tokenGenerator,
    IUserService userService,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    RefreshTokenOptions options,
    ILogger<RefreshTokenService> logger) : IRefreshTokenService
{
    // Yeni giriş = yeni oturum ailesi. Mutlak süre burada başlar ve rotation boyunca uzamaz
    public Task<IssuedRefreshToken> StartSessionAsync(long userId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(ct =>
        {
            var now = timeProvider.GetUtcNow();
            return Task.FromResult(Issue(userId, Guid.NewGuid(), now, now + options.AbsoluteTtl));
        }, cancellationToken);

    // Eski token tüketilir, aynı ailede yenisi çıkar. null = geçersiz (sebep dışarı sızmaz).
    // DİKKAT: reuse tespitinde exception FIRLATILMAZ: exception transaction'ı geri alır, aile iptali kaybolurdu
    public Task<RotationResult> RotateAsync(string? rawToken, CancellationToken cancellationToken = default)
    {
        if (rawToken is null || JavaString.IsBlank(rawToken))
        {
            return Task.FromResult(RotationResult.Invalid);
        }

        return unitOfWork.ExecuteAsync(async ct =>
        {
            var now = timeProvider.GetUtcNow();

            var token = await repository.FindByTokenHashAsync(tokenGenerator.Hash(rawToken), ct);
            if (token is null)
            {
                return RotationResult.Invalid;
            }

            // Kullanıcı kilidi: revoke-all/logout ile yarışta yeni token iptalden kaçmasın. Okuma kilitten ÖNCE yapıldı (userId'yi
            // bilmek için); bayat okuma güvenli, çünkü MarkUsedIfUnusedAsync kilit alındıktan sonra revoked_at/used_at'i taze görür
            await repository.LockUserAsync(token.UserId, ct);

            // Kullanılmış token TEKRAR geldi: biri kopyalamış olabilir. Tüm aile iptal, kullanıcı yeniden giriş yapar
            if (token.IsUsed)
            {
                await repository.RevokeFamilyAsync(token.FamilyId, now, ct);
                logger.LogWarning("Refresh token yeniden kullanıldı, aile iptal edildi: userId={UserId}, familyId={FamilyId}",
                    token.UserId, token.FamilyId);
                return RotationResult.Invalid;
            }
            if (!token.IsActive(now))
            {
                return RotationResult.Invalid;
            }

            // Kullanıcı artık yoksa ya da silinme bekliyorsa oturum devam etmez
            var status = await userService.FindEmailStatusAsync(token.UserId, ct);
            var pendingDeletion = await userService.FindDeletionRequestedAtAsync(token.UserId, ct) is not null;
            if (status is null || pendingDeletion)
            {
                await repository.RevokeFamilyAsync(token.FamilyId, now, ct);
                return RotationResult.Invalid;
            }

            // Java hatası #3: Java'da "oku -> kontrol et -> işaretle" ayrı adımlardı; aynı token'la iki eşzamanlı istek ikisi de
            // "kullanılmamış" görüp ikisi de başarılı olabilirdi (iki geçerli oturum). Atomik UPDATE ... WHERE used_at IS NULL: yalnız biri 1 satır alır.
            // Kaybeden boş döner ve AİLE İPTAL EDİLMEZ: bu çalıntı değil, aynı istemcinin çift isteği (iki sekme) olabilir
            if (await repository.MarkUsedIfUnusedAsync(token.Id, now, ct) == 0)
            {
                return RotationResult.LostRace;
            }
            // Bellekteki nesne de aynı durumda olsun (kalıcı yazım yukarıdaki UPDATE ile yapıldı; entity izlenmediği için ikinci yazım yok)
            token.MarkUsed(now);

            var next = Issue(token.UserId, token.FamilyId, now, token.FamilyExpiresAt);
            return RotationResult.Rotated(new RotatedSession(token.UserId, status.Verified, next));
        }, cancellationToken);
    }

    // Logout: bu cihazın oturumu (ailesi). Bilinmeyen/boş token sessizce geçilir (idempotent)
    public Task RevokeSessionAsync(string? rawToken, CancellationToken cancellationToken = default)
    {
        if (rawToken is null || JavaString.IsBlank(rawToken))
        {
            return Task.CompletedTask;
        }

        return unitOfWork.ExecuteAsync(async ct =>
        {
            var token = await repository.FindByTokenHashAsync(tokenGenerator.Hash(rawToken), ct);
            if (token is not null)
            {
                await repository.LockUserAsync(token.UserId, ct);
                await repository.RevokeFamilyAsync(token.FamilyId, timeProvider.GetUtcNow(), ct);
            }
        }, cancellationToken);
    }

    // Şifre değişti / hesap silme istendi / "tüm cihazlardan çık"
    public Task RevokeAllForUserAsync(long userId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(
            async ct =>
            {
                await repository.LockUserAsync(userId, ct);
                await repository.RevokeAllForUserAsync(userId, timeProvider.GetUtcNow(), ct);
            }, cancellationToken);

    public Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(ct => repository.DeleteExpiredAsync(timeProvider.GetUtcNow(), ct), cancellationToken);

    // Yeni token'ın süresi: kayan süre, ama ailenin mutlak süresini ASLA aşamaz
    private IssuedRefreshToken Issue(long userId, Guid familyId, DateTimeOffset now, DateTimeOffset familyExpiresAt)
    {
        var slidingExpiry = now + options.Ttl;
        var expiresAt = slidingExpiry < familyExpiresAt ? slidingExpiry : familyExpiresAt;

        var rawToken = tokenGenerator.Generate();
        repository.Add(RefreshToken.Issue(userId, familyId, tokenGenerator.Hash(rawToken), expiresAt, familyExpiresAt));
        return new IssuedRefreshToken(rawToken, expiresAt);
    }
}
