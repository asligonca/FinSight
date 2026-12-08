using FinSight.Modules.Auth.Dtos;

namespace FinSight.Modules.Auth.Services;

// Refresh token oturumları: public yüzey (controller ve diğer servisler), uygulama internal
public interface IRefreshTokenService
{
    // Yeni giriş = yeni oturum ailesi. Mutlak süre burada başlar ve rotation boyunca uzamaz
    Task<IssuedRefreshToken> StartSessionAsync(long userId, CancellationToken cancellationToken = default);

    // Eski token tüketilir, aynı ailede yenisi çıkar. null = geçersiz (sebep dışarı sızmaz).
    // Reuse tespitinde exception FIRLATILMAZ: exception transaction'ı geri alır, aile iptali kaybolurdu
    Task<RotatedSession?> RotateAsync(string? rawToken, CancellationToken cancellationToken = default);

    // Logout: bu cihazın oturumu (ailesi). Bilinmeyen/boş token sessizce geçilir (idempotent)
    Task RevokeSessionAsync(string? rawToken, CancellationToken cancellationToken = default);

    // Şifre değişti / hesap silme istendi / "tüm cihazlardan çık"
    Task RevokeAllForUserAsync(long userId, CancellationToken cancellationToken = default);

    // Süresi dolanları siler (temizlik job'u). Dönüş: silinen sayısı
    Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default);
}
