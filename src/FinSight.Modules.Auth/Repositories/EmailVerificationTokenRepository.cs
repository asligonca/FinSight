using FinSight.Modules.Auth.Entities;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinSight.Modules.Auth.Repositories;

internal sealed class EmailVerificationTokenRepository(FinSightDbContext db) : IEmailVerificationTokenRepository
{
    private DbSet<EmailVerificationToken> Tokens => db.Set<EmailVerificationToken>();

    public Task<EmailVerificationToken?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
        => Tokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public async Task<long?> FindUserIdByTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
        => await Tokens.AsNoTracking().Where(t => t.TokenHash == tokenHash).Select(t => (long?)t.UserId).FirstOrDefaultAsync(cancellationToken);

    public Task<EmailVerificationToken?> FindByUserIdAndUsedAtIsNullAsync(long userId, CancellationToken cancellationToken)
        => Tokens.FirstOrDefaultAsync(t => t.UserId == userId && t.UsedAt == null, cancellationToken);

    // JPQL: DELETE FROM EmailVerificationToken t WHERE t.userId = :userId AND t.usedAt IS NULL
    public Task<int> DeleteUnusedByUserIdAsync(long userId, CancellationToken cancellationToken)
        => Tokens.Where(t => t.UserId == userId && t.UsedAt == null).ExecuteDeleteAsync(cancellationToken);

    public void Add(EmailVerificationToken token) => Tokens.Add(token);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public async Task LockUserAsync(long userId, CancellationToken cancellationToken)
        => _ = await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({userId})", cancellationToken);
}
