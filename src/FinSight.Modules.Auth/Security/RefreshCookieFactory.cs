using FinSight.Modules.Auth.Dtos;
using FinSight.SharedKernel.Configuration;

namespace FinSight.Modules.Auth.Security;

public sealed class RefreshCookieFactory(TimeProvider clock, bool secure, string sameSite)
{
    public const string CookieName = "refresh_token";
    public const string CookiePath = "/api/auth";

    public RefreshCookieFactory(TimeProvider clock, RefreshCookieOptions options)
        : this(clock, options.Secure, options.SameSite)
    {
    }

    public RefreshCookie Create(IssuedRefreshToken token)
    {
        var now = clock.GetUtcNow();
        var maxAge = token.ExpiresAt - now;
        return Build(token.RawToken, maxAge < TimeSpan.Zero ? TimeSpan.Zero : maxAge, now);
    }

    public RefreshCookie Clear() => Build(string.Empty, TimeSpan.Zero, clock.GetUtcNow());

    private RefreshCookie Build(string value, TimeSpan maxAge, DateTimeOffset now)
        => new(CookieName, value, CookiePath, maxAge, now, secure, httpOnly: true, sameSite);
}
