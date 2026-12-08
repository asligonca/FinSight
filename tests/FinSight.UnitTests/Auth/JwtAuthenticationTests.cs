using System.Net;
using System.Security.Claims;
using FinSight.Api.Security;
using FinSight.SharedKernel.Security;
using FinSight.UnitTests.Support;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Tokens;
using static FinSight.UnitTests.Support.JwtTestSupport;

namespace FinSight.UnitTests.Auth;

// JWT middleware (Spring SecurityConfig: oauth2ResourceServer + authorizeHttpRequests + SecurityErrorHandler) gerçek TestServer hattında
public class JwtAuthenticationTests
{
    // Java GlobalExceptionHandler.handleAuthentication gövdesi; instance = istek yolu
    private static string Unauthorized(string path) =>
        "{\"type\":\"about:blank\",\"title\":\"Unauthorized\",\"status\":401,"
        + "\"detail\":\"Authentication required: token is missing, invalid or expired\",\"instance\":\"" + path + "\"}";

    private static Task<TestApp> StartAsync(FakeTimeProvider? clock = null) => JwtTestSupport.StartAsync(
        services => services.AddAuthorizationBuilder().AddPolicy("Never", p => p.RequireAssertion(_ => false)),
        app =>
        {
            // Java izin listesindeki her uç (yöntem + yol) için küçük bir uç; controller'lar sonraki adımda gelecek
            foreach (var (method, path) in PublicEndpoints.Entries)
            {
                app.MapMethods(path, [method], () => "public-ok");
            }

            app.MapGet("/api/users/me", (ICurrentUser user) => $"user:{user.UserId}");
            app.MapPatch("/api/users/me", (ICurrentUser user) => $"patched:{user.UserId}");
            app.MapGet("/api/claims", (ClaimsPrincipal principal) =>
                string.Join(',', principal.Claims.Select(c => c.Type).Order()) + $"|verified={principal.IsEmailVerified()}");
            app.MapGet("/api/never", () => "unreachable").RequireAuthorization("Never");
        },
        clock);

    private static async Task AssertUnauthorizedAsync(HttpResponseMessage response, string path)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().Should().Be("Bearer");
        response.Content.Headers.ContentType!.ToString().Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync()).Should().Be(Unauthorized(path));
    }

    // ---------- 401: token yok / sahte / süresi dolmuş / yanlış algoritma -> hepsi AYNI cevap ----------

    [Fact]
    public async Task Me_withoutToken_returns401ProblemDetail()
    {
        await using var app = await StartAsync();

        var response = await app.Client.GetAsync("/api/users/me");

        await AssertUnauthorizedAsync(response, "/api/users/me");
    }

    [Fact]
    public async Task Me_withInvalidToken_returns401WithoutLeakingReason()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Get, "/api/users/me", "not-a-real-token"));

        await AssertUnauthorizedAsync(response, "/api/users/me");
    }

    [Fact]
    public async Task InvalidTokens_allGetTheIdenticalResponse()
    {
        await using var app = await StartAsync();
        var valid = app.AccessToken(2);
        var tokens = new Dictionary<string, string>
        {
            ["garbage"] = "sahte",
            ["three garbage segments"] = "aaa.bbb.ccc",
            ["wrong secret"] = WrongSecret(),
            ["alg none"] = Unsigned(),
            ["HS512"] = SignedWith(SecurityAlgorithms.HmacSha512),
            ["HS384"] = SignedWith(SecurityAlgorithms.HmacSha384),
            ["RS256"] = Rsa(),
            ["no exp"] = WithoutExpiration(),
            ["tampered payload"] = Tampered(valid),
            ["truncated signature"] = valid[..^4],
        };

        string? reference = null;
        foreach (var (name, token) in tokens)
        {
            var response = await app.Client.SendAsync(Request(HttpMethod.Get, "/api/users/me", token));

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, name);
            response.Headers.WwwAuthenticate.ToString().Should().Be("Bearer", name);
            var body = await response.Content.ReadAsStringAsync();
            reference ??= body;
            body.Should().Be(reference, name);
        }
        reference.Should().Be(Unauthorized("/api/users/me"));
    }

    // Kontrol: elle imzalanan HS256 token (SignedWith) kabul edilir; yani HS384/HS512'nin reddi imza hesabından değil, algoritmadandır
    [Fact]
    public async Task ManuallySignedHs256Token_isAccepted_provingTheHs384AndHs512RejectionsAreAboutTheAlgorithm()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Get, "/api/users/me", SignedWith(SecurityAlgorithms.HmacSha256)));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("user:2");
    }

    [Fact]
    public async Task ExpiredToken_returns401_sameBody()
    {
        var clock = TestClock.Create(Now);
        await using var app = await StartAsync(clock);
        var token = app.AccessToken(2);   // 5 dk geçerli

        // 5 dk + 60 sn tolerans geçince
        clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(61));
        var response = await app.Client.SendAsync(Request(HttpMethod.Get, "/api/users/me", token));

        await AssertUnauthorizedAsync(response, "/api/users/me");
    }

    [Fact]
    public async Task ExpiredToken_withinTheSixtySecondClockSkew_isStillAccepted()
    {
        var clock = TestClock.Create(Now);
        await using var app = await StartAsync(clock);
        var token = app.AccessToken(2);

        clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(59));
        var response = await app.Client.SendAsync(Request(HttpMethod.Get, "/api/users/me", token));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task PatchMe_withoutToken_returns401AndTouchesNothing()
    {
        await using var app = await StartAsync();

        var request = new HttpRequestMessage(HttpMethod.Patch, "/api/users/me")
        {
            Content = new StringContent("{\"firstName\":\"Fatma\"}", System.Text.Encoding.UTF8, "application/json"),
        };
        var response = await app.Client.SendAsync(request);

        await AssertUnauthorizedAsync(response, "/api/users/me");
    }

    // ---------- geçerli token ----------

    [Fact]
    public async Task ValidToken_authenticates_andCurrentUserIsTheSubClaim()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Get, "/api/users/me", app.AccessToken(42)));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("user:42");
    }

    [Fact]
    public async Task ValidToken_claimsKeepTheirRawNames_noInboundClaimMapping()
    {
        await using var app = await StartAsync();

        var verified = await app.Client.SendAsync(Request(HttpMethod.Get, "/api/claims", app.AccessToken(2, emailVerified: true)));
        var unverified = await app.Client.SendAsync(Request(HttpMethod.Get, "/api/claims", app.AccessToken(2, emailVerified: false)));

        // MapInboundClaims=false: "sub" ClaimTypes.NameIdentifier'a çevrilmez
        (await verified.Content.ReadAsStringAsync()).Should().Be("email_verified,exp,iat,iss,sub|verified=True");
        (await unverified.Content.ReadAsStringAsync()).Should().Be("email_verified,exp,iat,iss,sub|verified=False");
    }

    [Fact]
    public async Task ValidToken_schemeNameIsCaseInsensitive()
    {
        await using var app = await StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/users/me");
        request.Headers.TryAddWithoutValidation("Authorization", "bEaReR " + app.AccessToken(5));

        var response = await app.Client.SendAsync(request);

        (await response.Content.ReadAsStringAsync()).Should().Be("user:5");
    }

    // ---------- izin listesi (Java SecurityConfig, birebir) ----------

    [Fact]
    public void PublicEndpoints_areExactlyTheJavaPermitAllList()
    {
        PublicEndpoints.Entries.Should().BeEquivalentTo(new (string, string)[]
        {
            ("POST", "/api/auth/register"),
            ("POST", "/api/auth/login"),
            ("POST", "/api/auth/restore"),
            ("POST", "/api/auth/refresh"),
            ("POST", "/api/auth/logout"),
            ("POST", "/api/auth/google"),
            ("POST", "/api/auth/google/restore"),
            ("GET", "/api/health"),
            ("GET", "/api/auth/verify-email"),
            ("POST", "/api/auth/verify-email"),
        });
        PublicEndpoints.IsPublic("DELETE", "/error").Should().BeTrue();   // requestMatchers("/error"): her yöntem
    }

    [Theory]
    [InlineData("POST", "/api/auth/register")]
    [InlineData("POST", "/api/auth/login")]
    [InlineData("POST", "/api/auth/restore")]
    [InlineData("POST", "/api/auth/refresh")]
    [InlineData("POST", "/api/auth/logout")]
    [InlineData("POST", "/api/auth/google")]
    [InlineData("POST", "/api/auth/google/restore")]
    [InlineData("GET", "/api/health")]
    [InlineData("GET", "/api/auth/verify-email")]
    [InlineData("POST", "/api/auth/verify-email")]
    public async Task PublicEndpoint_withoutToken_returns200(string method, string path)
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(new HttpMethod(method), path));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("public-ok");
    }

    [Theory]
    [InlineData("POST", "/api/auth/login")]
    [InlineData("GET", "/api/health")]
    public async Task PublicEndpoint_withInvalidBearer_returns401_likeSpring(string method, string path)
    {
        await using var app = await StartAsync();

        // Spring BearerTokenAuthenticationFilter: token VARSA ve geçersizse permitAll uçta da 401
        var response = await app.Client.SendAsync(Request(new HttpMethod(method), path, "not-a-real-token"));

        await AssertUnauthorizedAsync(response, path);
    }

    [Fact]
    public async Task PublicEndpoint_withExpiredBearer_returns401()
    {
        var clock = TestClock.Create(Now);
        await using var app = await StartAsync(clock);
        var token = app.AccessToken(2);
        clock.Advance(TimeSpan.FromHours(1));

        var response = await app.Client.SendAsync(Request(HttpMethod.Post, "/api/auth/login", token));

        await AssertUnauthorizedAsync(response, "/api/auth/login");
    }

    [Fact]
    public async Task PublicEndpoint_withValidBearer_returns200()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Post, "/api/auth/login", app.AccessToken(2)));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task NonBearerAuthorizationScheme_isIgnored_publicEndpointStays200_protectedGets401()
    {
        await using var app = await StartAsync();

        var publicRequest = Request(HttpMethod.Get, "/api/health");
        publicRequest.Headers.TryAddWithoutValidation("Authorization", "Basic dXNlcjpwYXNz");
        var protectedRequest = Request(HttpMethod.Get, "/api/users/me");
        protectedRequest.Headers.TryAddWithoutValidation("Authorization", "Basic dXNlcjpwYXNz");

        (await app.Client.SendAsync(publicRequest)).StatusCode.Should().Be(HttpStatusCode.OK);
        await AssertUnauthorizedAsync(await app.Client.SendAsync(protectedRequest), "/api/users/me");
    }

    [Theory]
    [InlineData("Bearer")]          // token'sız
    [InlineData("Bearer ")]
    [InlineData("Bearer  two-spaces")]
    [InlineData("Bearer a b")]
    [InlineData("Bearer a$b")]
    [InlineData("Bearer a=b")]       // '=' yalnız sonda olabilir
    [InlineData("Bearerx token")]    // "bearer" ile başlıyor ama biçim bozuk
    public async Task MalformedBearerHeader_returns401_evenOnPublicEndpoints(string header)
    {
        await using var app = await StartAsync();
        var request = Request(HttpMethod.Get, "/api/health");
        request.Headers.TryAddWithoutValidation("Authorization", header);

        var response = await app.Client.SendAsync(request);

        await AssertUnauthorizedAsync(response, "/api/health");
    }

    // Spring requestMatchers yöntem + yolu KATI eşler: izinli olmayan her kombinasyon kilitli
    [Theory]
    [InlineData("GET", "/api/auth/login")]       // yöntem yanlış
    [InlineData("POST", "/api/health")]
    [InlineData("HEAD", "/api/health")]          // Java'da HEAD de eşleşmez (yalnız GET)
    [InlineData("PUT", "/api/auth/register")]
    [InlineData("POST", "/api/auth/login/")]     // sonda eğik çizgi (Spring 6: eşleşmez)
    [InlineData("POST", "/API/AUTH/LOGIN")]      // büyük/küçük harf duyarlı
    [InlineData("POST", "/api/auth/logout-all")]
    [InlineData("GET", "/api/auth/providers")]
    public async Task NotExactlyAllowListed_withoutToken_returns401(string method, string path)
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(new HttpMethod(method), path));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().Should().Be("Bearer");
        // HEAD yanıtının gövdesi yoktur; diğerlerinde aynı ProblemDetail
        if (method != "HEAD")
        {
            (await response.Content.ReadAsStringAsync()).Should().Be(Unauthorized(path));
        }
    }

    // ---------- bilinmeyen yollar: kimlik doğrulama 404 üretiminden ÖNCE ----------

    [Fact]
    public async Task UnknownPath_withoutToken_returns401_not404()
    {
        await using var app = await StartAsync();

        var response = await app.Client.GetAsync("/api/does-not-exist");

        await AssertUnauthorizedAsync(response, "/api/does-not-exist");
    }

    [Fact]
    public async Task UnknownPath_withValidToken_returns404ProblemDetail()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Get, "/api/does-not-exist", app.AccessToken(2)));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Not Found\",\"status\":404,\"detail\":\"No static resource api/does-not-exist.\",\"instance\":\"/api/does-not-exist\"}");
    }

    [Fact]
    public async Task UnknownPath_withInvalidToken_returns401()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Get, "/api/does-not-exist", "garbage"));

        await AssertUnauthorizedAsync(response, "/api/does-not-exist");
    }

    [Fact]
    public async Task WrongMethodOnKnownPath_withoutToken_returns401_notMethodNotAllowed()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Delete, "/api/users/me"));

        await AssertUnauthorizedAsync(response, "/api/users/me");
    }

    [Fact]
    public async Task WrongMethodOnKnownPath_withValidToken_returns405ProblemDetail()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Delete, "/api/users/me", app.AccessToken(2)));

        response.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
    }

    // ---------- 403 ----------

    [Fact]
    public async Task AuthenticatedButNotAllowed_returns403ProblemDetail()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Get, "/api/never", app.AccessToken(2)));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/problem+json");
        response.Headers.Contains("WWW-Authenticate").Should().BeFalse();
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Forbidden\",\"status\":403,"
            + "\"detail\":\"You do not have permission to access this resource\",\"instance\":\"/api/never\"}");
    }

    [Fact]
    public async Task NotAuthenticatedOnAPolicyProtectedEndpoint_returns401_not403()
    {
        await using var app = await StartAsync();

        var response = await app.Client.GetAsync("/api/never");

        await AssertUnauthorizedAsync(response, "/api/never");
    }

    // ---------- email_verified yardımcısı ----------

    [Fact]
    public void IsEmailVerified_readsTheClaim_andDefaultsToFalse()
    {
        static ClaimsPrincipal With(params Claim[] claims) => new(new ClaimsIdentity(claims, "Test"));

        With(new Claim("email_verified", "true", ClaimValueTypes.Boolean)).IsEmailVerified().Should().BeTrue();
        With(new Claim("email_verified", "True")).IsEmailVerified().Should().BeTrue();
        With(new Claim("email_verified", "false")).IsEmailVerified().Should().BeFalse();
        With(new Claim("email_verified", "1")).IsEmailVerified().Should().BeFalse();
        With(new Claim("email_verified", "")).IsEmailVerified().Should().BeFalse();
        With().IsEmailVerified().Should().BeFalse();
    }
}
