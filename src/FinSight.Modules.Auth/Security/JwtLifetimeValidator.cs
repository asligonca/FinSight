using Microsoft.IdentityModel.Tokens;

namespace FinSight.Modules.Auth.Security;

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
