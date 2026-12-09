using FinSight.Modules.Auth.Entities;

namespace FinSight.Modules.Auth.Repositories;

internal interface IEmailVerificationTokenRepository
{
    Task<EmailVerificationToken?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    Task<long?> FindUserIdByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    Task<EmailVerificationToken?> FindByUserIdAndUsedAtIsNullAsync(long userId, CancellationToken cancellationToken);

    Task<int> DeleteUnusedByUserIdAsync(long userId, CancellationToken cancellationToken);

    void Add(EmailVerificationToken token);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    Task LockUserAsync(long userId, CancellationToken cancellationToken);
}
