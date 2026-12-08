using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Events;

namespace FinSight.Modules.Auth.Services;

public interface IEmailVerificationService
{
    // Yeni doğrulama token'ı çıkarır. DB'ye sadece hash yazılır. Dönüş: HAM token (mailde gidecek; bir daha okunamaz).
    // email: user modülünden gelen NORMALİZE email (snapshot, Ders 13)
    Task<string> IssueTokenAsync(long userId, string email, CancellationToken cancellationToken = default);

    // Tek transaction: token "kullanıldı" + kullanıcının doğrulanması birlikte commit olur. Geçersiz her durum AYNI sonucu verir.
    // EN DIŞ çağrı olmalıdır (başka bir unit of work'ün içinden çağrılmaz): kullanıcı adresi bu arada başkasına geçtiyse
    // commit anındaki uk_users_email ihlali burada INVALID'e çevrilir (Java hatası #5)
    Task<EmailVerificationResult> VerifyAsync(string? rawToken, CancellationToken cancellationToken = default);

    // "Tekrar gönder": userId JWT'nin sub'ından gelir (IDOR yok). Bekleyen yeni adres varsa mail ONA gider
    Task<ResendResult> ResendAsync(long userId, CancellationToken cancellationToken = default);

    // Bekleme kontrolü + yeni token + mail olayı. "Tekrar gönder" ve email değişikliği ORTAK kullanır
    Task SendVerificationAsync(long userId, string email, VerificationPurpose purpose, CancellationToken cancellationToken = default);
}
