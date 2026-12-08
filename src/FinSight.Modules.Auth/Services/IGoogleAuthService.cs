using FinSight.Modules.Auth.Dtos;

namespace FinSight.Modules.Auth.Services;

// "Google ile giriş". Sonrası (oturum açma, silinme kontrolü) şifreli girişle AYNI: IAuthService'in ortak adımları
public interface IGoogleAuthService
{
    Task<AuthSession> LoginAsync(GoogleLoginRequest request, CancellationToken cancellationToken = default);

    // Silinme bekleyen hesabı Google ile geri alır (şifresi olmayan hesaplar /restore'u kullanamaz)
    Task RestoreAsync(GoogleLoginRequest request, CancellationToken cancellationToken = default);
}
