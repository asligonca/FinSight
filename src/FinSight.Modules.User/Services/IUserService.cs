using FinSight.Modules.User.Dtos;

namespace FinSight.Modules.User.Services;

// Auth modülünün ve controller'ın kullandığı TEK yüzey: entity görünmez, yalnız DTO'lar. Uygulama internal.
// Java @Transactional metotları burada IUnitOfWork içinde çalışır (dıştaki transaction'a katılır).
public interface IUserService
{
    Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken = default);

    // Email trim + küçük harfe (Java toLowerCase(Locale.ROOT)) çevrilir; uk_users_email ihlali EmailAlreadyExistsException olur
    Task<CreatedUser> CreateUserAsync(string firstName, string? lastName, string email, CancellationToken cancellationToken = default);

    Task<long?> FindIdByEmailAsync(string email, CancellationToken cancellationToken = default);

    // Kullanıcı yoksa UserNotFoundException
    Task<UserProfile> GetProfileAsync(long userId, CancellationToken cancellationToken = default);

    // Sadece gönderilen alanlar değişir. Telefon başkasındaysa uk_users_phone ihlali PhoneAlreadyExistsException olur.
    // email BURADA değişmez: ayrı, doğrulamalı akış var (pending_email)
    Task<UserProfile> UpdateProfileAsync(long userId, ProfileUpdate update, CancellationToken cancellationToken = default);

    Task<EmailStatus?> FindEmailStatusAsync(long userId, CancellationToken cancellationToken = default);

    Task MarkEmailVerifiedAsync(long userId, CancellationToken cancellationToken = default);

    // Yeni adresi "bekleyen" olarak yazar, email'e DOKUNMAZ. Dönüş: normalize edilmiş yeni adres.
    // Başkasının (ya da kendi) adresi ise EmailAlreadyExistsException
    Task<string> RequestEmailChangeAsync(long userId, string newEmail, CancellationToken cancellationToken = default);

    // Doğrulama linkine tıklanınca: bekleyen adres giriş adresi olur. Dönüş: false -> bekleyen adres yok ya da bu arada başkası aldı
    Task<bool> ConfirmPendingEmailAsync(long userId, CancellationToken cancellationToken = default);

    // Silme isteği verilmişse ne zaman verildiği; yoksa (ya da kullanıcı yoksa) null
    Task<DateTimeOffset?> FindDeletionRequestedAtAsync(long userId, CancellationToken cancellationToken = default);

    Task RequestDeletionAsync(long userId, DateTimeOffset now, CancellationToken cancellationToken = default);

    Task RestoreAsync(long userId, CancellationToken cancellationToken = default);

    // Purge job'u kullanır: deleted_at < cutoff olan hesaplar kalıcı silinir. Dönüş: silinen sayısı
    Task<int> PurgeDeletedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default);

    // Purge job'u kullanır: e-postasını hiç doğrulamamış ve created_at < cutoff olan hesaplar kalıcı silinir. Dönüş: silinen sayısı
    Task<int> PurgeUnverifiedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default);
}
