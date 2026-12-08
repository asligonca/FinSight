using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinSight.UnitTests.Support;

// Adım 4'e kadar gerçek JWT yok: "X-Test-Sub: 2" başlığı varsa 'sub' claim'li bir kullanıcı doğrulanır, yoksa kimlik yok.
// Web testleri kimlik doğrulamanın NASIL yapıldığını değil, controller'ın doğrulanmış kullanıcıyı nasıl kullandığını sınar.
// (Java'daki 401/403 beklentileri gerçek JWT hattıyla adım 7'de sınanır.)
public sealed class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";
    public const string SubjectHeader = "X-Test-Sub";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(SubjectHeader, out var subject))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var identity = new ClaimsIdentity([new Claim("sub", subject.ToString())], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
