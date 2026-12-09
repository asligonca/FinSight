using FinSight.Modules.Auth.Entities;

namespace FinSight.Modules.Auth.Repositories;

internal interface IRefreshTokenRepository
{
    Task<RefreshToken?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    void Add(RefreshToken token);

    Task LockUserAsync(long userId, CancellationToken cancellationToken);

    Task<int> MarkUsedIfUnusedAsync(long id, DateTimeOffset now, CancellationToken cancellationToken);

    Task<int> RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<int> RevokeAllForUserAsync(long userId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
