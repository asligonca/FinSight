using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;

namespace FinSight.Modules.Auth.Repositories;

internal interface IUserIdentityRepository
{
    Task<UserIdentity?> FindByUserIdAndProviderAsync(long userId, AuthProvider provider, CancellationToken cancellationToken);

    Task<UserIdentity?> FindByProviderAndProviderUserIdAsync(AuthProvider provider, string providerUserId, CancellationToken cancellationToken);

    Task<IReadOnlyList<UserIdentity>> FindAllByUserIdAsync(long userId, CancellationToken cancellationToken);

    void Add(UserIdentity identity);

    Task<int> DeleteByUserIdAndProviderAsync(long userId, AuthProvider provider, CancellationToken cancellationToken);
}
