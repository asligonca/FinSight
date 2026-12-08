using System.Security.Claims;

namespace FinSight.Api.Security;

public static class ClaimsPrincipalExtensions
{
    public const string EmailVerifiedClaim = "email_verified";

    // JWT'deki email_verified claim'i: token çıktığı andaki durum (en çok access TTL kadar bayat). Claim yoksa ya da bozuksa false
    // (güvenli yön: doğrulanmış sayma). JsonWebTokenHandler JSON boolean'ı "true"/"false" metnine çevirir.
    public static bool IsEmailVerified(this ClaimsPrincipal user)
        => bool.TryParse(user.FindFirst(EmailVerifiedClaim)?.Value, out var verified) && verified;
}
