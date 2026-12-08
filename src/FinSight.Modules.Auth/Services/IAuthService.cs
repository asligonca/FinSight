using FinSight.Modules.Auth.Dtos;

namespace FinSight.Modules.Auth.Services;

public interface IAuthService
{
    Task<RegisterResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

    // Yanlış şifre / olmayan email / LOCAL kimliği olmayan hesap -> BadCredentialsException (hepsi aynı cevap)
    Task<AuthSession> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    // Giriş sonrası ortak adım (şifre ve Google girişi): yeni oturum ailesi + access token.
    // Doğrulanmamış kullanıcı da giriş yapar (resend-verification Bearer ister); kısıt token'daki claim ile uygulanır
    Task<AuthSession> IssueSessionAsync(long userId, CancellationToken cancellationToken = default);

    // Cookie'deki refresh token ile yeni access token + yeni refresh token (rotation). Invalid = geçersiz, LostRace = eşzamanlı istek kazandı
    Task<RefreshResult> RefreshAsync(string? rawRefreshToken, CancellationToken cancellationToken = default);

    // Bu cihazdan çıkış. Token geçersizse de sorun değil (idempotent)
    Task LogoutAsync(string? rawRefreshToken, CancellationToken cancellationToken = default);

    // Tüm cihazlardan çıkış
    Task LogoutAllAsync(long userId, CancellationToken cancellationToken = default);

    // Kimlik tekrar doğrulanır (mevcut şifre YA DA Google ID token), yeni şifre kaydedilir. Google-only hesapta "şifre belirleme" olur.
    // TÜM oturumlar kapanır
    Task ChangePasswordAsync(long userId, ChangePasswordRequest request, CancellationToken cancellationToken = default);

    // Kullanıcının bağlı giriş yöntemleri
    Task<IReadOnlyList<AuthProvider>> LinkedProvidersAsync(long userId, CancellationToken cancellationToken = default);

    // Email değiştirme: giriş adresi DEĞİŞMEZ, yeni adres "bekleyen" olur ve doğrulama maili ONA gider. Yalnız doğrulanmış hesap yapabilir
    Task ChangeEmailAsync(long userId, ChangeEmailRequest request, CancellationToken cancellationToken = default);

    // Silme isteği: hesap hemen silinmez, deleted_at işaretlenir. Tüm oturumlar kapanır
    Task RequestAccountDeletionAsync(long userId, ConfirmPasswordRequest request, CancellationToken cancellationToken = default);

    // Silinme bekleyen hesabı geri alır (şifreyle). Bilinçli adım: login otomatik geri almaz
    Task RestoreAccountAsync(LoginRequest credentials, CancellationToken cancellationToken = default);

    // Kimliği ZATEN doğrulanmış kullanıcının silme isteğini geri alır (şifre ya da Google ile)
    Task RestorePendingAsync(long userId, CancellationToken cancellationToken = default);

    // Kimliği doğrulanmış kullanıcının hesabı silinme bekliyorsa AccountPendingDeletionException (süre dolmuşsa BadCredentialsException)
    Task RejectIfPendingDeletionAsync(long userId, CancellationToken cancellationToken = default);
}
