using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinSight.Modules.Auth.Repositories;

internal sealed class UserIdentityRepository(FinSightDbContext db) : IUserIdentityRepository
{
    private DbSet<UserIdentity> Identities => db.Set<UserIdentity>();

    public Task<UserIdentity?> FindByUserIdAndProviderAsync(long userId, AuthProvider provider, CancellationToken cancellationToken)
        => Identities.FirstOrDefaultAsync(i => i.UserId == userId && i.Provider == provider, cancellationToken);

    public Task<UserIdentity?> FindByProviderAndProviderUserIdAsync(AuthProvider provider, string providerUserId, CancellationToken cancellationToken)
        => Identities.FirstOrDefaultAsync(i => i.Provider == provider && i.ProviderUserId == providerUserId, cancellationToken);

    public async Task<IReadOnlyList<UserIdentity>> FindAllByUserIdAsync(long userId, CancellationToken cancellationToken)
        // Java sırası veritabanına bağlıydı (belirsiz); burada oluşturulma sırası (id) ile sabitlendi
        => await Identities.Where(i => i.UserId == userId).OrderBy(i => i.Id).ToListAsync(cancellationToken);

    public void Add(UserIdentity identity) => Identities.Add(identity);

    // JPQL: DELETE FROM UserIdentity i WHERE i.userId = :userId AND i.provider = :provider
    public Task<int> DeleteByUserIdAndProviderAsync(long userId, AuthProvider provider, CancellationToken cancellationToken)
        => Identities.Where(i => i.UserId == userId && i.Provider == provider).ExecuteDeleteAsync(cancellationToken);
}
