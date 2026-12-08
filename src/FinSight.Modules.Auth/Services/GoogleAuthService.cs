using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;
using FinSight.Modules.Auth.Exceptions;
using FinSight.Modules.Auth.Repositories;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.User.Dtos;
using FinSight.Modules.User.Exceptions;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinSight.Modules.Auth.Services;

// "Google ile giriş". Sonrası (oturum açma, silinme kontrolü) şifreli girişle AYNI: IAuthService'in ortak adımları
internal sealed class GoogleAuthService(
    IGoogleIdTokenVerifier verifier,
    IUserService userService,
    IUserIdentityRepository identityRepository,
    IRefreshTokenService refreshTokenService,
    IAuthService authService,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IGoogleAuthService
{
    // Google ID token BİR kez doğrulanır. Aynı Google hesabıyla eşzamanlı ilk girişler (iki sekme, çift tıklama) ikisi de "kayıt yok"
    // görüp birlikte yazar; kaybeden tarafın yazımı benzersizlik kısıtına çarpar (500/409 olurdu). Kaybeden işlem geri alınır
    // (izleyici de temizlenir) ve AYNI profille bir kez daha denenir: bu kez kazananın bağlı kimliğini bulur.
    public async Task<AuthSession> LoginAsync(GoogleLoginRequest request, CancellationToken cancellationToken = default)
    {
        var profile = await verifier.VerifyAsync(request.IdToken, cancellationToken);
        try
        {
            return await LoginOnceAsync(profile, cancellationToken);
        }
        catch (Exception e) when (!unitOfWork.InTransaction && IsConcurrentFirstLogin(e))
        {
            return await LoginOnceAsync(profile, cancellationToken);
        }
    }

    private Task<AuthSession> LoginOnceAsync(GoogleProfile profile, CancellationToken cancellationToken)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var userId = await ResolveUserAsync(profile, ct);

            await authService.RejectIfPendingDeletionAsync(userId, ct);
            return await authService.IssueSessionAsync(userId, ct);
        }, cancellationToken);

    // Yeni kullanıcı dalında e-posta kısıtı (EmailAlreadyExists), kimlik yazımında iki kimlik kısıtından biri
    private static bool IsConcurrentFirstLogin(Exception e)
        => e is EmailAlreadyExistsException
           || (e is DbUpdateException
               && (PostgresErrors.IsUniqueViolation(e, "uk_user_identities_provider_puid")
                   || PostgresErrors.IsUniqueViolation(e, "uk_user_identities_user_provider")));

    // Silinme bekleyen hesabı Google ile geri alır (şifresi olmayan hesaplar /restore'u kullanamaz)
    public Task RestoreAsync(GoogleLoginRequest request, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var profile = await verifier.VerifyAsync(request.IdToken, ct);
            var linked = await identityRepository.FindByProviderAndProviderUserIdAsync(AuthProvider.GOOGLE, profile.Sub, ct)
                         ?? throw new GoogleTokenInvalidException();
            await authService.RestorePendingAsync(linked.UserId, ct);
        }, cancellationToken);

    // 1) Bu Google hesabı zaten bağlı → o kullanıcı.  2) Aynı email'de yerel hesap var → bağla.  3) Yok → oluştur.
    private async Task<long> ResolveUserAsync(GoogleProfile profile, CancellationToken ct)
    {
        var linked = await identityRepository.FindByProviderAndProviderUserIdAsync(AuthProvider.GOOGLE, profile.Sub, ct);
        if (linked is not null)
        {
            linked.RecordLogin(timeProvider.GetUtcNow());
            return linked.UserId;
        }

        // Henüz bağlı değil: email'e güvenip eşleştirmek/hesap açmak için Google'ın "doğrulandı" demesi şart
        if (!profile.EmailVerified)
        {
            throw new GoogleTokenInvalidException();
        }

        var existingId = await userService.FindIdByEmailAsync(profile.Email, ct);
        var userId = existingId is { } id
            ? await ClaimExistingAccountAsync(id, profile, ct)
            : await CreateGoogleUserAsync(profile, ct);

        var identity = UserIdentity.External(userId, AuthProvider.GOOGLE, profile.Sub);
        identity.RecordLogin(timeProvider.GetUtcNow());
        identityRepository.Add(identity);
        return userId;
    }

    // Aynı email'de yerel hesap var. Google email'in sahibini kanıtladı.
    // Yerel hesabın emaili DOĞRULANMAMIŞSA şifresi saldırganın koyduğu şifre olabilir (önceden kayıt, "pre-hijacking"):
    // o şifreyle giriş silinir, eldeki oturumlar kapanır, profil verisi sıfırlanır, hesap Google sahibine geçer.
    // Doğrulanmışsa sadece bağlanır. Doğrulanmamış hesap silinme bekliyorsa (deleted_at) o istek de saldırganındır: kullanıcı geri alınır,
    // yoksa saldırgan "hesabı sil" diyerek gerçek sahibi 403 ACCOUNT_PENDING_DELETION ile dışarıda bırakırdı (pre-hijack kilitleme).
    // Doğrulanmış hesapta deleted_at'e DOKUNULMAZ: o silme isteği gerçek sahibinindir (403 davranışı Java gibi kalır).
    private async Task<long> ClaimExistingAccountAsync(long userId, GoogleProfile profile, CancellationToken ct)
    {
        // Bu hesaba zaten BAŞKA bir Google hesabı bağlı (aynı email'li farklı Google kimliği): sessizce ikinciyi bağlama
        if (await identityRepository.FindByUserIdAndProviderAsync(userId, AuthProvider.GOOGLE, ct) is not null)
        {
            throw new GoogleTokenInvalidException();
        }
        var status = await userService.FindEmailStatusAsync(userId, ct) ?? throw new UserNotFoundException(userId);
        if (!status.Verified)
        {
            await identityRepository.DeleteByUserIdAndProviderAsync(userId, AuthProvider.LOCAL, ct);
            await refreshTokenService.RevokeAllForUserAsync(userId, ct);
            await userService.MarkEmailVerifiedAsync(userId, ct);
            // Profil bilgisi de kayıt eden kişinin girdiği veri: ad Google'dan gelir, telefon/doğum tarihi temizlenir
            await userService.UpdateProfileAsync(userId, new ProfileUpdate(
                new ProfileUpdate.Change<string?>(profile.FirstName), new ProfileUpdate.Change<string?>(profile.LastName),
                new ProfileUpdate.Change<string?>(null), new ProfileUpdate.Change<DateOnly?>(null)), ct);
            if (await userService.FindDeletionRequestedAtAsync(userId, ct) is not null)
            {
                await userService.RestoreAsync(userId, ct);
            }
        }
        return userId;
    }

    // Yeni kullanıcı: email'i Google doğruladığı için doğrulanmış başlar; şifresi yok (sonra belirleyebilir)
    private async Task<long> CreateGoogleUserAsync(GoogleProfile profile, CancellationToken ct)
    {
        var created = await userService.CreateUserAsync(profile.FirstName, profile.LastName, profile.Email, ct);
        await userService.MarkEmailVerifiedAsync(created.Id, ct);
        return created.Id;
    }
}
