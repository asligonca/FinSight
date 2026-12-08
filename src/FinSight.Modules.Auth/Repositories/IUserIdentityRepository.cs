using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;

namespace FinSight.Modules.Auth.Repositories;

// Java UserIdentityRepository karşılığı: Java'daki TÜM sorgular burada. internal: entity modül dışına sızmasın.
internal interface IUserIdentityRepository
{
    Task<UserIdentity?> FindByUserIdAndProviderAsync(long userId, AuthProvider provider, CancellationToken cancellationToken);

    // Harici girişte: Google'ın sabit kimliğiyle (sub) bağlı hesabı bul
    Task<UserIdentity?> FindByProviderAndProviderUserIdAsync(AuthProvider provider, string providerUserId, CancellationToken cancellationToken);

    Task<IReadOnlyList<UserIdentity>> FindAllByUserIdAsync(long userId, CancellationToken cancellationToken);

    // JPA save(yeni): INSERT, unit of work commit'inde yazılır
    void Add(UserIdentity identity);

    // TEK SQL, hemen çalışır (türetilmiş silme sona kalır, sonraki INSERT önce gider). Çağıran transaction içinde olmalı. Dönüş: silinen satır
    Task<int> DeleteByUserIdAndProviderAsync(long userId, AuthProvider provider, CancellationToken cancellationToken);
}
