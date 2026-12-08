using FinSight.Modules.Auth.Entities;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinSight.Modules.Auth.Repositories;

internal sealed class RefreshTokenRepository(FinSightDbContext db) : IRefreshTokenRepository
{
    // pg_advisory_xact_lock(ns, userId) için ad alanı. EmailVerification kilidi tek argümanlı (bigint) biçimdedir; iki argümanlı
    // biçim ayrı anahtar uzayıdır, yani birbirleriyle çakışmaz. 0x52544B4E = "RTKN"
    internal const int LockNamespace = 0x52544B4E;

    private DbSet<RefreshToken> Tokens => db.Set<RefreshToken>();

    public Task<RefreshToken?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
        => Tokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    // Kullanıcı başına transaction kapsamlı kilit: rotate ile revoke-all/logout SIRAYA girer. Yoksa rotate yeni token'ı eklerken
    // revoke-all onu göremez, iptalden kaçan aktif token kalırdı. userId bigint; iki argümanlı biçim int ister, üst/alt 32 bit
    // katlanır (çakışma yalnız gereksiz bir sıralama demektir, doğruluğu bozmaz)
    public async Task LockUserAsync(long userId, CancellationToken cancellationToken)
    {
        var key = unchecked((int)(userId ^ (userId >> 32)));
        _ = await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({LockNamespace}, {key})", cancellationToken);
    }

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
