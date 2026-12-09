using FinSight.Modules.Auth.Dtos;

namespace FinSight.Modules.Auth.Services;

public interface IRefreshTokenService
{
    Task<IssuedRefreshToken> StartSessionAsync(long userId, CancellationToken cancellationToken = default);

    Task<RotationResult> RotateAsync(string? rawToken, CancellationToken cancellationToken = default);

    Task RevokeSessionAsync(string? rawToken, CancellationToken cancellationToken = default);

    Task RevokeAllForUserAsync(long userId, CancellationToken cancellationToken = default);

    Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default);
}
