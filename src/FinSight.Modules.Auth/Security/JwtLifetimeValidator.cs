using Microsoft.IdentityModel.Tokens;

namespace FinSight.Modules.Auth.Security;

// Spring JwtTimestampValidator(clockSkew) karşılığı, ama saat TimeProvider'dan (karar #6: tek zaman kaynağı; IdentityModel'in kendi
// doğrulayıcısı sistem saatini kullanır ve test/FakeTimeProvider ile oynatılamaz).
//   süresi doldu: şimdi - tolerans > exp        henüz geçerli değil: şimdi + tolerans < nbf
// exp ZORUNLU (kendi token'larımız ve Google token'ları her zaman taşır; Spring'de exp'siz token geçerdi, burada reddedilir).
public static class JwtLifetimeValidator
{
    public static LifetimeValidator Create(TimeProvider clock, TimeSpan clockSkew)
        => (notBefore, expires, _, _) =>
        {
            if (expires is null)
            {
                return false;
            }

            var now = clock.GetUtcNow().UtcDateTime;
            if (now - clockSkew > expires.Value.ToUniversalTime())
            {
                return false;
            }
            return notBefore is null || now + clockSkew >= notBefore.Value.ToUniversalTime();
        };
}
