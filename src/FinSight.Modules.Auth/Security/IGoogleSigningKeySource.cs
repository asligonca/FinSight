using Microsoft.IdentityModel.Tokens;

namespace FinSight.Modules.Auth.Security;

// Google ID token imzasını doğrulayan açık anahtarların kaynağı. Üretimde Google'ın JWKS adresi (önbellekli),
// testte bellekteki RSA anahtarı: doğrulama KURALLARI aynı kalır, yalnız anahtar kaynağı değişir (Java: NimbusJwtDecoder.withPublicKey)
public interface IGoogleSigningKeySource
{
    // keyId verilmişse yalnız o kimlikli anahtarlar; null ise tüm RSA imza anahtarları (Nimbus: kid'siz token hepsini dener).
    // Anahtarlara ulaşılamazsa SigningKeysUnavailableException
    Task<IReadOnlyList<SecurityKey>> GetSigningKeysAsync(string? keyId, CancellationToken cancellationToken);
}

public sealed class SigningKeysUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
