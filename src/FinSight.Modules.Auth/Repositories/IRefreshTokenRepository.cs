using FinSight.Modules.Auth.Entities;

namespace FinSight.Modules.Auth.Repositories;

internal interface IRefreshTokenRepository
{
    // İZLENMEZ (no-tracking): "kullanıldı" işareti dirty checking ile DEĞİL, tek atomik UPDATE ile yazılır (MarkUsedIfUnusedAsync)
    Task<RefreshToken?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    void Add(RefreshToken token);

    // Kullanıcının refresh token işlemlerini (rotate, logout, tümünü iptal) sıraya sokan pg_advisory_xact_lock(ns, userId);
    // çağıran transaction içinde olmalı, commit/rollback'te kendiliğinden düşer
    Task LockUserAsync(long userId, CancellationToken cancellationToken);

    // Aşağıdakiler TEK SQL ile çalışır; çağıran transaction içinde olmalı. Dönüş: etkilenen satır sayısı

    // Java hatası #3: UPDATE refresh_tokens SET used_at = @now WHERE id = @id AND used_at IS NULL (+ revoked_at IS NULL: araya giren logout'u ezmesin).
    // İki eşzamanlı refresh'ten yalnız biri 1 alır
    Task<int> MarkUsedIfUnusedAsync(long id, DateTimeOffset now, CancellationToken cancellationToken);

    // Bir oturum ailesini iptal et (logout, ya da eski token tekrar gelince)
    Task<int> RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken);

    // Kullanıcının TÜM oturumları (şifre değişti, hesap silme istendi, "tüm cihazlardan çık")
    Task<int> RevokeAllForUserAsync(long userId, DateTimeOffset now, CancellationToken cancellationToken);

    // Süresi dolanlar zaten geçersiz: tablo şişmesin. expires_at < now VEYA family_expires_at < now (katı '<', Java gibi)
    Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
