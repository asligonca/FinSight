using FinSight.Modules.Auth.Entities;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinSight.Modules.Auth.Repositories;

internal sealed class RefreshTokenRepository(FinSightDbContext db) : IRefreshTokenRepository
{
    private DbSet<RefreshToken> Tokens => db.Set<RefreshToken>();

    public Task<RefreshToken?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
        => Tokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public void Add(RefreshToken token) => Tokens.Add(token);

    public Task<int> MarkUsedIfUnusedAsync(long id, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var utcNow = now.ToUniversalTime();
        return Tokens.Where(t => t.Id == id && t.UsedAt == null && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, utcNow), cancellationToken);
    }

    // JPQL: UPDATE RefreshToken t SET t.revokedAt = :now WHERE t.familyId = :familyId AND t.revokedAt IS NULL
    public Task<int> RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var utcNow = now.ToUniversalTime();
        return Tokens.Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, utcNow), cancellationToken);
    }

    // JPQL: UPDATE RefreshToken t SET t.revokedAt = :now WHERE t.userId = :userId AND t.revokedAt IS NULL
    public Task<int> RevokeAllForUserAsync(long userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var utcNow = now.ToUniversalTime();
        return Tokens.Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, utcNow), cancellationToken);
    }

    // JPQL: DELETE FROM RefreshToken t WHERE t.expiresAt < :now OR t.familyExpiresAt < :now
    public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var utcNow = now.ToUniversalTime();
        return Tokens.Where(t => t.ExpiresAt < utcNow || t.FamilyExpiresAt < utcNow)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
