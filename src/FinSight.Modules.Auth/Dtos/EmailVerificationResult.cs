namespace FinSight.Modules.Auth.Dtos;

// INVALID: bulunamadı, süresi dolmuş, kullanılmış, email değişmiş, kullanıcı yok. Hepsi AYNI sonuç (Ders 13).
public enum EmailVerificationResult
{
    VERIFIED,
    ALREADY_VERIFIED,
    INVALID,
}
