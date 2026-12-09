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
    public Task<IssuedRefreshToken> StartSessionAsync(long userId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(ct =>
        {
            var now = timeProvider.GetUtcNow();
            return Task.FromResult(Issue(userId, Guid.NewGuid(), now, now + options.AbsoluteTtl));
        }, cancellationToken);

    public Task<RotationResult> RotateAsync(string? rawToken, CancellationToken cancellationToken = default)
    {
        if (rawToken is null || TextNormalizer.IsBlank(rawToken))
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

            await repository.LockUserAsync(token.UserId, ct);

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

            var status = await userService.FindEmailStatusAsync(token.UserId, ct);
            var pendingDeletion = await userService.FindDeletionRequestedAtAsync(token.UserId, ct) is not null;
            if (status is null || pendingDeletion)
            {
                await repository.RevokeFamilyAsync(token.FamilyId, now, ct);
                return RotationResult.Invalid;
            }

            if (await repository.MarkUsedIfUnusedAsync(token.Id, now, ct) == 0)
            {
                return RotationResult.LostRace;
            }
            token.MarkUsed(now);

            var next = Issue(token.UserId, token.FamilyId, now, token.FamilyExpiresAt);
            return RotationResult.Rotated(new RotatedSession(token.UserId, status.Verified, next));
        }, cancellationToken);
    }

    public Task RevokeSessionAsync(string? rawToken, CancellationToken cancellationToken = default)
    {
        if (rawToken is null || TextNormalizer.IsBlank(rawToken))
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

    public Task RevokeAllForUserAsync(long userId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(
            async ct =>
            {
                await repository.LockUserAsync(userId, ct);
                await repository.RevokeAllForUserAsync(userId, timeProvider.GetUtcNow(), ct);
            }, cancellationToken);

    public Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(ct => repository.DeleteExpiredAsync(timeProvider.GetUtcNow(), ct), cancellationToken);

    private IssuedRefreshToken Issue(long userId, Guid familyId, DateTimeOffset now, DateTimeOffset familyExpiresAt)
    {
        var slidingExpiry = now + options.Ttl;
        var expiresAt = slidingExpiry < familyExpiresAt ? slidingExpiry : familyExpiresAt;

        var rawToken = tokenGenerator.Generate();
        repository.Add(RefreshToken.Issue(userId, familyId, tokenGenerator.Hash(rawToken), expiresAt, familyExpiresAt));
        return new IssuedRefreshToken(rawToken, expiresAt);
    }
}
