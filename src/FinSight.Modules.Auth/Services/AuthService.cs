using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;
using FinSight.Modules.Auth.Events;
using FinSight.Modules.Auth.Exceptions;
using FinSight.Modules.Auth.Repositories;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.User.Exceptions;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using FinSight.SharedKernel.Text;
using FinSight.SharedKernel.Web;

namespace FinSight.Modules.Auth.Services;

internal sealed class AuthService(
    IUserService userService,
    IUserIdentityRepository identities,
    IPasswordHasher passwordHasher,
    TimeProvider timeProvider,
    IJwtService jwtService,
    IEmailVerificationService emailVerificationService,
    IDomainEvents events,
    AccountDeletionPolicy deletionPolicy,
    IRefreshTokenService refreshTokenService,
    IGoogleIdTokenVerifier googleVerifier,
    IUnitOfWork unitOfWork,
    IRefreshTokenRepository refreshTokenRepository,
    ILogger<AuthService>? logger = null) : IAuthService
{
    // Denetim izi (OWASP A09): kim/ne zaman bilgisi için yalnızca userId yazılır. E-posta, şifre ve token ASLA loglanmaz
    private readonly ILogger _audit = logger ?? NullLogger<AuthService>.Instance;

    // E-posta varlığı sızdırılmaz: mevcut e-posta da yeni kayıtla AYNI yanıtı alar (201, aynı gövde), sessizce hiçbir şey yazılmaz
    // ve mail gitmez. Java'da burada 409 EMAIL_ALREADY_EXISTS vardı; bu bilinçli bir sapmadır (K10).
    public async Task<RegisterResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        // Hash HER yolda (yeni / mevcut e-posta / yarış kaybı) bir kez hesaplanır: BCrypt maliyeti baskın olduğundan yanıt süresinden
        // e-postanın varlığı çıkarılamaz. Transaction dışında yapılır ki yavaş hash sırasında DB bağlantısı tutulmasın
        var passwordHash = passwordHasher.Hash(request.Password);
        var response = new RegisterResponse(JavaCase.Lower(JavaString.Trim(request.Email)));

        try
        {
            await unitOfWork.ExecuteAsync(async ct =>
            {
                if (await userService.ExistsByEmailAsync(request.Email, ct))
                {
                    return; // sessiz yol: yeni kullanıcı yok, doğrulama maili yok, mevcut hesap değişmez
                }

                var created = await userService.CreateUserAsync(request.FirstName, request.LastName, request.Email, ct);
                identities.Add(UserIdentity.Local(created.Id, passwordHash));

                // Mail burada GÖNDERİLMEZ: olay commit sonrası dinleyici tarafından işlenir (Ders 46)
                var rawToken = await emailVerificationService.IssueTokenAsync(created.Id, created.Email, ct);
                events.Raise(new VerificationEmailRequested(created.Id, created.Email, rawToken, VerificationPurpose.REGISTRATION));
            }, cancellationToken);
        }
        catch (EmailAlreadyExistsException) when (!unitOfWork.InTransaction)
        {
            // Eşzamanlı aynı e-posta kaydı: ExistsBy ikisinde de "yok" dedi, uk_users_email (23505) kaybedeni düşürdü ve transaction
            // geri alındı (kullanıcı, kimlik, token, olay yok). Kaybeden de kazananla aynı 201'i alır; 500 ya da 409 sızıntısı olmaz
        }
        return response;
    }

    // Dirty checking için transaction şart: Add yok, UPDATE commit'te otomatik (Ders 36)
    public async Task<AuthSession> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            return await unitOfWork.ExecuteAsync(async ct =>
            {
                // Yanlış şifre / olmayan email → BadCredentialsException buradan çıkar, yakalanmaz (Ders 33, 25)
                var (authUser, identity) = await AuthenticateAsync(request.Email, request.Password, ct);

                // Sıra önemli: şifre DOĞRULANDIKTAN sonra bakılır, yoksa silinme bekleyen hesapların varlığı sızar
                await RejectIfPendingDeletionAsync(authUser.UserId, ct);

                identity.RecordLogin(timeProvider.GetUtcNow());

                var session = await IssueSessionAsync(authUser.UserId, ct);
                _audit.LogInformation("Login succeeded: userId={UserId}", authUser.UserId);
                return session;
            }, cancellationToken);
        }
        catch (BadCredentialsException)
        {
            // Hesap var mı yok mu bilgisi loga da yazılmaz (log erişimi olan biri için de sızıntı olmasın)
            _audit.LogWarning("Login failed: bad credentials");
            throw;
        }
    }

    // Giriş sonrası ortak adım (şifre ve Google girişi): yeni oturum ailesi + access token.
    // Doğrulanmamış kullanıcı da giriş yapar (resend-verification Bearer ister); kısıt token'daki claim ile uygulanır
    public Task<AuthSession> IssueSessionAsync(long userId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var status = await userService.FindEmailStatusAsync(userId, ct) ?? throw new UserNotFoundException(userId);

            var refreshToken = await refreshTokenService.StartSessionAsync(userId, ct);
            return new AuthSession(jwtService.GenerateAccessToken(userId, status.Verified), jwtService.AccessTokenTtlSeconds, refreshToken);
        }, cancellationToken);

    // Cookie'deki refresh token ile yeni access token + yeni refresh token (rotation). null = geçersiz
    public Task<RefreshResult> RefreshAsync(string? rawRefreshToken, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var result = await refreshTokenService.RotateAsync(rawRefreshToken, ct);
            if (result.Session is not { } session)
            {
                return result.Outcome == RefreshOutcome.LostRace ? RefreshResult.LostRace : RefreshResult.Invalid;
            }
            return RefreshResult.Rotated(new AuthSession(
                jwtService.GenerateAccessToken(session.UserId, session.EmailVerified),
                jwtService.AccessTokenTtlSeconds,
                session.RefreshToken));
        }, cancellationToken);

    // Bu cihazdan çıkış. Token geçersizse de sorun değil (idempotent)
    public Task LogoutAsync(string? rawRefreshToken, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(ct => refreshTokenService.RevokeSessionAsync(rawRefreshToken, ct), cancellationToken);

    // Tüm cihazlardan çıkış
    public Task LogoutAllAsync(long userId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            await refreshTokenService.RevokeAllForUserAsync(userId, ct);
            _audit.LogInformation("Logout from all devices: userId={UserId}", userId);
        }, cancellationToken);

    // Kimlik tekrar doğrulanır (mevcut şifre YA DA Google ID token), yeni şifre kaydedilir. Google ile açılmış,
    // henüz şifresi olmayan hesapta bu "şifre belirleme" olur (LOCAL kimlik ilk kez oluşur).
    // TÜM oturumlar kapanır (çalınmış oturum şifreyle birlikte düşsün): kullanıcı yeniden giriş yapar.
    // Eldeki access token en çok TTL (5 dk) kadar çalışır
    public async Task ChangePasswordAsync(long userId, ChangePasswordRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            await ChangePasswordOnceAsync(userId, request, cancellationToken);
        }
        catch (DbUpdateException e) when (!unitOfWork.InTransaction && PostgresErrors.IsUniqueViolation(e, "uk_user_identities_user_provider"))
        {
            // Google-only hesapta iki eşzamanlı "şifre belirleme" ikisi de LOCAL kimliği yok görüp ekledi; kaybeden geri alındı.
            // İkinci denemede kazananın kimliği bulunur ve hash'i güncellenir (son yazan kazanır)
            await ChangePasswordOnceAsync(userId, request, cancellationToken);
        }
    }

    private Task ChangePasswordOnceAsync(long userId, ChangePasswordRequest request, CancellationToken cancellationToken)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            await ConfirmIdentityAsync(userId, request.CurrentPassword, request.GoogleIdToken, ct);

            var newHash = passwordHasher.Hash(request.NewPassword);
            var identity = await identities.FindByUserIdAndProviderAsync(userId, AuthProvider.LOCAL, ct);
            if (identity is not null)
            {
                identity.ChangePassword(newHash);
            }
            else
            {
                identities.Add(UserIdentity.Local(userId, newHash));
            }
            await refreshTokenService.RevokeAllForUserAsync(userId, ct);
            _audit.LogInformation("Password changed, all sessions revoked: userId={UserId}", userId);
        }, cancellationToken);

    // Kullanıcının bağlı giriş yöntemleri (frontend: hassas işlemde şifre mi Google mı sorulacak)
    public async Task<IReadOnlyList<AuthProvider>> LinkedProvidersAsync(long userId, CancellationToken cancellationToken = default)
        => [.. (await identities.FindAllByUserIdAsync(userId, cancellationToken)).Select(i => i.Provider)];

    // Email değiştirme: giriş adresi (email) DEĞİŞMEZ, yeni adres "bekleyen" olur ve doğrulama maili ONA gider.
    // Linke tıklanınca geçiş olur (IEmailVerificationService.VerifyAsync). Sadece doğrulanmış hesap yapabilir.
    public Task ChangeEmailAsync(long userId, ChangeEmailRequest request, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            await ConfirmIdentityAsync(userId, request.CurrentPassword, request.GoogleIdToken, ct);

            var status = await userService.FindEmailStatusAsync(userId, ct) ?? throw new UserNotFoundException(userId);
            if (!status.Verified)
            {
                throw new EmailNotVerifiedException();
            }

            var newEmail = await userService.RequestEmailChangeAsync(userId, request.NewEmail, ct);
            await emailVerificationService.SendVerificationAsync(userId, newEmail, VerificationPurpose.EMAIL_CHANGE, ct);
            // Eski adrese uyarı: hesabı ele geçiren biri emaili sessizce değiştiremesin
            events.Raise(new EmailChangeNoticeRequested(userId, status.Email, newEmail));
            _audit.LogInformation("Email change requested: userId={UserId}", userId);
        }, cancellationToken);

    // Silme isteği: hesap hemen silinmez, deleted_at işaretlenir; bekleme süresi sonunda purge job'u siler.
    // Tüm oturumlar kapanır; refresh de silinme bekleyen hesaba token vermez
    public Task RequestAccountDeletionAsync(long userId, ConfirmPasswordRequest request, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            await ConfirmIdentityAsync(userId, request.CurrentPassword, request.GoogleIdToken, ct);
            await userService.RequestDeletionAsync(userId, timeProvider.GetUtcNow(), ct);
            await refreshTokenService.RevokeAllForUserAsync(userId, ct);
            _audit.LogInformation("Account deletion requested: userId={UserId}", userId);
        }, cancellationToken);

    // Silinme bekleyen hesabı geri alır. Bilinçli adım: login otomatik geri almaz (kazara iptal olmasın)
    public Task RestoreAccountAsync(LoginRequest credentials, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var (authUser, _) = await AuthenticateAsync(credentials.Email, credentials.Password, ct);
            await RestorePendingAsync(authUser.UserId, ct);
        }, cancellationToken);

    // Kimliği ZATEN doğrulanmış kullanıcının silme isteğini geri alır (şifre ya da Google ile)
    public Task RestorePendingAsync(long userId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var requestedAt = await userService.FindDeletionRequestedAtAsync(userId, ct);
            if (requestedAt is null)
            {
                return; // silinme beklemiyor, yapılacak bir şey yok
            }
            RejectIfPurgeDue(requestedAt.Value);
            await userService.RestoreAsync(userId, ct);
            _audit.LogInformation("Account deletion cancelled (restored): userId={UserId}", userId);
        }, cancellationToken);

    // Kimliği doğrulanmış kullanıcının hesabı silinme bekliyorsa 403 (süre dolmuşsa fiilen yok: 401)
    public async Task RejectIfPendingDeletionAsync(long userId, CancellationToken cancellationToken = default)
    {
        var requestedAt = await userService.FindDeletionRequestedAtAsync(userId, cancellationToken);
        if (requestedAt is null)
        {
            return;
        }
        RejectIfPurgeDue(requestedAt.Value);
        throw new AccountPendingDeletionException(deletionPolicy.PurgeAt(requestedAt.Value));
    }

    // ---------- yardımcılar ----------

    // Java'da AuthenticationManager + AuthUserDetailsService'in işi. Olmayan kullanıcı, LOCAL kimliği olmayan (Google-only) hesap ve
    // yanlış şifre AYNI BadCredentialsException'ı verir; ilk iki durumda da sahte hash'e karşı Verify(raw, null) çalışır ki
    // cevap SÜRESİ "kayıtlı değil" ile "yanlış şifre"yi ayırt ettirmesin (user enumeration)
    private async Task<(AuthUser User, UserIdentity Identity)> AuthenticateAsync(string email, string password, CancellationToken ct)
    {
        // Doğrulama filtresi null/boş şifreyi zaten reddeder; Spring de boş şifreyi BadCredentials sayardı
        var raw = password ?? string.Empty;

        var userId = await userService.FindIdByEmailAsync(email, ct);
        if (userId is not null)
        {
            // Kullanıcı kilidi, LOCAL kimlik okunup bcrypt doğrulanmadan ÖNCE: change-password / hesap silme (RevokeAllForUser) aynı
            // kilidi alır. Kilitsizken login eski hash'i okuyup (yavaş) doğrularken şifre değişir ve tüm oturumlar iptal edilir;
            // ardından login yeni bir refresh token yazar ve eski şifreyle açılan oturum iptalden kaçardı. Kilitle login ya
            // değişimden sonra yeni hash'i görüp 401 alır ya da token'ı iptalden önce yazılmış olur. Kullanıcı yoksa kilit yok
            // (sahte-hash zamanlaması korunur). Çağıranlar UoW içindedir: kilit commit'e kadar tutulur
            await refreshTokenRepository.LockUserAsync(userId.Value, ct);
        }
        var identity = userId is null ? null : await identities.FindByUserIdAndProviderAsync(userId.Value, AuthProvider.LOCAL, ct);
        if (userId is null || identity is null)
        {
            passwordHasher.Verify(raw, null);
            throw new BadCredentialsException();
        }

        if (!passwordHasher.Verify(raw, identity.PasswordHash))
        {
            throw new BadCredentialsException();
        }
        return (new AuthUser(userId.Value, email, identity.PasswordHash!), identity);
    }

    // Süre dolmuş ama purge job'u henüz çalışmamışsa hesap fiilen yok sayılır: yanlış şifre ile aynı cevap
    private void RejectIfPurgeDue(DateTimeOffset requestedAt)
    {
        if (timeProvider.GetUtcNow() >= deletionPolicy.PurgeAt(requestedAt))
        {
            throw new BadCredentialsException();
        }
    }

    // Giriş yapmış kullanıcıdan kimliğini TEKRAR ister: çalınmış access token tek başına hassas işlem yapamasın.
    // İki yol: mevcut şifre ya da bu hesaba bağlı Google hesabının taze ID token'ı (Google-only hesapların şifresi yok).
    // Geçersiz Google token'ı da 400'e çevrilir: 401 frontend'de "access token düştü, refresh et" anlamına gelir
    private async Task ConfirmIdentityAsync(long userId, string? currentPassword, string? googleIdToken, CancellationToken ct)
    {
        try
        {
            await ConfirmIdentityCoreAsync(userId, currentPassword, googleIdToken, ct);
        }
        catch (InvalidCurrentPasswordException)
        {
            _audit.LogWarning("Re-authentication failed for a sensitive action: userId={UserId}", userId);
            throw;
        }
    }

    private async Task ConfirmIdentityCoreAsync(long userId, string? currentPassword, string? googleIdToken, CancellationToken ct)
    {
        if (googleIdToken is not null && !JavaString.IsBlank(googleIdToken))
        {
            GoogleProfile profile;
            try
            {
                profile = await googleVerifier.VerifyAsync(googleIdToken, ct);
            }
            catch (GoogleTokenInvalidException)
            {
                throw new InvalidCurrentPasswordException();
            }
            var google = await identities.FindByUserIdAndProviderAsync(userId, AuthProvider.GOOGLE, ct);
            var ownGoogleAccount = google is not null && profile.Sub == google.ProviderUserId;
            if (!ownGoogleAccount)
            {
                throw new InvalidCurrentPasswordException();
            }
            return;
        }
        await ConfirmPasswordAsync(userId, currentPassword, ct);
    }

    private async Task ConfirmPasswordAsync(long userId, string? rawPassword, CancellationToken ct)
    {
        // şifresi yok (Google-only): şifreyle doğrulanamaz
        var identity = await identities.FindByUserIdAndProviderAsync(userId, AuthProvider.LOCAL, ct) ?? throw new InvalidCurrentPasswordException();
        if (rawPassword is null || !passwordHasher.Verify(rawPassword, identity.PasswordHash))
        {
            throw new InvalidCurrentPasswordException();
        }
    }
}
