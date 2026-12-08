using UserEntity = FinSight.Modules.User.Entities.User;

namespace FinSight.Modules.User.Repositories;

// Java UserRepository (Spring Data) karşılığı: Java'daki TÜM sorgular burada. internal: modül dışına entity sızmasın.
internal interface IUserRepository
{
    Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken);

    Task<UserEntity?> FindByEmailAsync(string email, CancellationToken cancellationToken);

    // Yalnız id, entity İZLENMEZ: giriş akışı kullanıcı kilidinden ÖNCE bunu çağırır; izlenen bayat entity kilitten sonra
    // FindByIdAsync'ten dönse eşzamanlı silme/geri alma isteğini göremezdi
    Task<long?> FindIdByEmailAsync(string email, CancellationToken cancellationToken);

    // JPA findById gibi önce izlenen (tracked) nesneye bakar; bulunan entity izlenir (dirty checking)
    Task<UserEntity?> FindByIdAsync(long id, CancellationToken cancellationToken);

    // JPA save(yeni) karşılığı: INSERT, SaveChangesAsync'te yazılır
    void Add(UserEntity user);

    // JPA flush karşılığı: bekleyen değişiklikleri hemen yazar (unique ihlali burada patlar)
    Task SaveChangesAsync(CancellationToken cancellationToken);

    // Kalıcı silme: TEK SQL. user_identities ve email_verification_tokens satırları DB'deki ON DELETE CASCADE ile gider.
    // Çağıran transaction içinde olmalı. Dönüş: silinen kullanıcı sayısı
    Task<int> DeleteByDeletedAtBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);

    // E-postası hiç doğrulanmamış ve created_at < cutoff olan kullanıcıları siler (kimlik/token satırları FK CASCADE ile gider).
    // Çağıran transaction içinde olmalı. Dönüş: silinen kullanıcı sayısı
    Task<int> DeleteUnverifiedCreatedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}
