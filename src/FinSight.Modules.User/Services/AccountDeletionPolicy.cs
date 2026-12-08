namespace FinSight.Modules.User.Services;

// "Silme isteğinden kaç gün sonra kalıcı silinir" kuralı TEK yerde: login'deki 403, restore ve purge job'u hep bunu kullanır
public sealed class AccountDeletionPolicy(TimeSpan grace)
{
    // Bu andan itibaren hesap geri alınamaz, kalıcı silinmeye aday
    public DateTimeOffset PurgeAt(DateTimeOffset deletionRequestedAt) => deletionRequestedAt + grace;

    // deleted_at bu andan ESKİ olan hesaplar kalıcı silinir
    public DateTimeOffset PurgeCutoff(DateTimeOffset now) => now - grace;
}
