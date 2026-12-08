namespace FinSight.Modules.User.Services;

// "Silme isteğinden kaç gün sonra kalıcı silinir" kuralı TEK yerde: login'deki 403, restore ve purge job'u hep bunu kullanır.
// unverifiedTtl: e-postasını hiç doğrulamamış hesapların kayıttan sonraki ömrü
public sealed class AccountDeletionPolicy(TimeSpan grace, TimeSpan? unverifiedTtl = null)
{
    private readonly TimeSpan _unverifiedTtl = unverifiedTtl ?? TimeSpan.FromDays(7);

    // created_at bu andan ESKİ ve e-postası doğrulanmamış hesaplar kalıcı silinir
    public DateTimeOffset UnverifiedCutoff(DateTimeOffset now) => now - _unverifiedTtl;

    // Bu andan itibaren hesap geri alınamaz, kalıcı silinmeye aday
    public DateTimeOffset PurgeAt(DateTimeOffset deletionRequestedAt) => deletionRequestedAt + grace;

    // deleted_at bu andan ESKİ olan hesaplar kalıcı silinir
    public DateTimeOffset PurgeCutoff(DateTimeOffset now) => now - grace;
}
