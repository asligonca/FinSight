using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;
using FinSight.Modules.Auth.Events;
using FinSight.Modules.Auth.Exceptions;
using FinSight.Modules.Auth.Repositories;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.User.Exceptions;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Configuration;
using FinSight.SharedKernel.Persistence;
using FinSight.SharedKernel.Text;
using Microsoft.EntityFrameworkCore;

namespace FinSight.Modules.Auth.Services;

internal sealed class EmailVerificationService(
    IEmailVerificationTokenRepository tokenRepository,
    IVerificationTokenGenerator tokenGenerator,
    IUserService userService,
    IDomainEvents events,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    EmailVerificationOptions options) : IEmailVerificationService
{
    private const string ActiveTokenIndex = "uk_email_verification_tokens_user_active";
    private const string UserEmailConstraint = "uk_users_email";

    // Yeni doğrulama token'ı çıkarır. DB'ye sadece hash yazılır.
    // Dönüş: HAM token (mailde gidecek; bir daha hiçbir yerden okunamaz).
    public Task<string> IssueTokenAsync(long userId, string email, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var now = timeProvider.GetUtcNow();

            // Önce sil: partial unique index (kullanılmamış token en fazla 1). Tek SQL, hemen çalışır
            await tokenRepository.DeleteUnusedByUserIdAsync(userId, ct);

            var rawToken = tokenGenerator.Generate();
            var tokenHash = tokenGenerator.Hash(rawToken);

            // Hazır: aynı tipte iki string (email, tokenHash) var → sırası karışmasın diye satır satır
            var token = EmailVerificationToken.Issue(
                userId,
                email,
                tokenHash,
                now + options.TokenTtl);

            // Yeni entity → Add şart (dirty checking sadece DB'den okunmuş entity'de çalışır)
            tokenRepository.Add(token);
            try
            {
                // Java hatası #4 (son savunma): INSERT burada yazılır ki partial unique index ihlali bu try içinde yakalansın.
                // Advisory lock'a rağmen (lock kullanmayan bir çağrı yolu için) ihlal 500 değil 429 olur
                await tokenRepository.SaveChangesAsync(ct);
            }
            catch (DbUpdateException e) when (PostgresErrors.IsUniqueViolation(e, ActiveTokenIndex))
            {
                throw new VerificationResendTooSoonException(CeilSeconds(options.ResendCooldown));
            }
            return rawToken;
        }, cancellationToken);

    // Tek transaction: token kullanıldı işareti (dirty checking) + kullanıcının doğrulanması birlikte commit olur.
    // Geçersiz her durum AYNI sonucu verir; sebep dışarı sızmaz.
    public async Task<EmailVerificationResult> VerifyAsync(string? rawToken, CancellationToken cancellationToken = default)
    {
        if (rawToken is null || JavaString.IsBlank(rawToken))
        {
            return EmailVerificationResult.INVALID;
        }

        try
        {
            return await unitOfWork.ExecuteAsync(ct => VerifyCoreAsync(rawToken, ct), cancellationToken);
        }
        catch (DbUpdateException e) when (PostgresErrors.IsUniqueViolation(e, UserEmailConstraint))
        {
            // Java hatası #5: UserService.ConfirmPendingEmail "adres boş mu" diye ÖNCEDEN bakar, ama bakış ile commit arasında
            // başkası aynı adresi alabilir; ihlal commit'te patlar (Java'da 500). Tüm transaction geri alındı: kullanıcı değişmedi,
            // token da HARCANMADI. Kullanıcıya "adres bu arada alındı" ile aynı cevap verilir (INVALID)
            return EmailVerificationResult.INVALID;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Son savunma: araya giren başka bir işlem (resend token'ı silip yenisini yazdı) "used_at" UPDATE'ini 0 satıra düşürdü.
            // Transaction geri alındı, token HARCANMADI; kullanıcıya geçersiz-bağlantı cevabı verilir (eskiden 500)
            return EmailVerificationResult.INVALID;
        }
    }

    private async Task<EmailVerificationResult> VerifyCoreAsync(string rawToken, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var tokenHash = tokenGenerator.Hash(rawToken);

        // Resend'in aldığı kullanıcı kilidi: sahibi bilmek için kilitsiz, İZLENMEYEN ön okuma; kilitten sonra token izlenerek TAZE
        // okunur. Yoksa resend token'ı silip yenisini yazarken biz bayat satırı işaretlemeye çalışır, 0 satır etkilenir ve 500 olurdu
        var userId = await tokenRepository.FindUserIdByTokenHashAsync(tokenHash, ct);
        if (userId is null)
        {
            return EmailVerificationResult.INVALID;
        }
        await tokenRepository.LockUserAsync(userId.Value, ct);

        var token = await tokenRepository.FindByTokenHashAsync(tokenHash, ct);
        if (token is null || !token.IsUsable(now))
        {
            return EmailVerificationResult.INVALID;
        }

        var status = await userService.FindEmailStatusAsync(token.UserId, ct);
        if (status is null)
        {
            return EmailVerificationResult.INVALID;
        }

        // Dal 1: token MEVCUT adres için çıkmış (kayıt doğrulaması)
        if (token.IsIssuedFor(status.Email))
        {
            token.MarkUsed(now);
            if (status.Verified)
            {
                return EmailVerificationResult.ALREADY_VERIFIED;
            }
            await userService.MarkEmailVerifiedAsync(token.UserId, ct);
            return EmailVerificationResult.VERIFIED;
        }

        // Dal 2: token BEKLEYEN yeni adres için çıkmış (email değişikliği). Tıklandı = adres kullanıcıya ait.
        // Bu arada başkası adresi aldıysa hesap değişmez, token da harcanmaz
        if (status.PendingEmail is not null && token.IsIssuedFor(status.PendingEmail))
        {
            if (!await userService.ConfirmPendingEmailAsync(token.UserId, ct))
            {
                return EmailVerificationResult.INVALID;
            }
            token.MarkUsed(now);
            return EmailVerificationResult.VERIFIED;
        }

        // Hiçbirine uymuyor: adres sonradan değişmiş / bekleyen adres iptal olmuş (Ders 13)
        return EmailVerificationResult.INVALID;
    }

    // "Tekrar gönder": userId JWT'nin sub'ından gelir (IDOR yok). Mail commit sonrası dinleyici ile gider.
    // Bekleyen yeni adres (email değişikliği) varsa mail ONA gider; yoksa ve doğrulanmışsa yapılacak bir şey yok.
    public Task<ResendResult> ResendAsync(long userId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var status = await userService.FindEmailStatusAsync(userId, ct) ?? throw new UserNotFoundException(userId);

            if (status.PendingEmail is not null)
            {
                await SendVerificationAsync(userId, status.PendingEmail, VerificationPurpose.EMAIL_CHANGE, ct);
                return ResendResult.SENT;
            }
            if (status.Verified)
            {
                return ResendResult.ALREADY_VERIFIED;
            }
            await SendVerificationAsync(userId, status.Email, VerificationPurpose.REGISTRATION, ct);
            return ResendResult.SENT;
        }, cancellationToken);

    // Bekleme kontrolü + yeni token + mail olayı. "Tekrar gönder" ve email değişikliği ORTAK kullanır:
    // email değiştirme isteği de aynı bekleme süresiyle sınırlı, başkasının adresine mail yağdırılamaz
    public Task SendVerificationAsync(long userId, string email, VerificationPurpose purpose, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            // Java hatası #4: kilitsiz iki eşzamanlı istek aynı anda bekleme kontrolünü geçip partial unique index'e çarpardı (500).
            // Kullanıcı başına advisory lock: istekler sıraya girer, ikincisi birincinin token'ını görüp bekleme süresine takılır (429)
            await tokenRepository.LockUserAsync(userId, ct);

            var now = timeProvider.GetUtcNow();

            // Bekleme kontrolü IssueToken'dan ÖNCE: IssueToken eski token'ı siler, created_at kaybolur (Ders 45)
            var previous = await tokenRepository.FindByUserIdAndUsedAtIsNullAsync(userId, ct);
            if (previous is not null)
            {
                var allowedAt = previous.CreatedAt + options.ResendCooldown;
                if (now < allowedAt)
                {
                    throw new VerificationResendTooSoonException(CeilSeconds(allowedAt - now));
                }
            }

            var rawToken = await IssueTokenAsync(userId, email, ct);
            events.Raise(new VerificationEmailRequested(userId, email, rawToken, purpose));
        }, cancellationToken);

    // Java: Duration.between(now, allowedAt).plusMillis(999).toSeconds() ("yukarı yuvarla", sondaki +999 ms Java'daki gibi korundu)
    private static long CeilSeconds(TimeSpan remaining)
        => (remaining + TimeSpan.FromMilliseconds(999)).Ticks / TimeSpan.TicksPerSecond;
}
