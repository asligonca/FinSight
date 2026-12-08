using System.Net;
using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Exceptions;
using FinSight.Modules.User.Exceptions;
using FinSight.SharedKernel.Web;
using FinSight.UnitTests.Support;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using static FinSight.UnitTests.Auth.Controllers.AuthWebHarness;

namespace FinSight.UnitTests.Auth.Controllers;

// Java AuthControllerTest (MockMvc -> TestServer): her Java testi aynı iddialarla. Servisler NSubstitute, kimlik gerçek JWT hattı.
// "verifyNoInteractions(x)" -> x.ReceivedCalls() boş. Sonda: Java'da test edilmeyen uçlar (register ...) ve cookie/JSON/başlık ayrıntıları.
public class AuthControllerTests
{
    private const string LoginJson = "{\"email\":\"ali@example.com\",\"password\":\"cok-uzun-bir-sifre-123\"}";
    private const string ChangePasswordJson = "{\"currentPassword\":\"eski-cok-uzun-sifre-1\",\"newPassword\":\"yeni-cok-uzun-sifre-2\"}";
    private const string ChangeEmailJson = "{\"currentPassword\":\"cok-uzun-bir-sifre-123\",\"newEmail\":\"yeni@example.com\"}";

    private readonly AuthWebHarness _h = new();

    // ---------- resend-verification ----------

    [Fact]
    public async Task ResendVerification_withoutToken_returns401AndDoesNotCallService()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/resend-verification"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        _h.EmailVerificationService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task ResendVerification_validJwt_usesSubjectAsUserIdAndReturnsResult()
    {
        _h.EmailVerificationService.ResendAsync(2, Arg.Any<CancellationToken>()).Returns(ResendResult.SENT);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/resend-verification", subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.NonValidated["Content-Type"].ToString().Should().Be("application/json");
        (await response.Content.ReadAsStringAsync()).Should().Be("{\"result\":\"SENT\"}");
        await _h.EmailVerificationService.Received(1).ResendAsync(2, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResendVerification_bodyContainsOtherUserId_isIgnored()
    {
        // IDOR/BOLA: gövdedeki userId yok sayılır, sadece token'ın sub'ı geçerli
        _h.EmailVerificationService.ResendAsync(2, Arg.Any<CancellationToken>()).Returns(ResendResult.SENT);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/resend-verification", "{\"userId\": 99}", subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await _h.EmailVerificationService.Received(1).ResendAsync(2, Arg.Any<CancellationToken>());
        await _h.EmailVerificationService.DidNotReceive().ResendAsync(99, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResendVerification_alreadyVerified_returns200WithAlreadyVerified()
    {
        _h.EmailVerificationService.ResendAsync(2, Arg.Any<CancellationToken>()).Returns(ResendResult.ALREADY_VERIFIED);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/resend-verification", subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await JsonAsync(response)).GetProperty("result").GetString().Should().Be("ALREADY_VERIFIED");
    }

    [Fact]
    public async Task ResendVerification_tooSoon_returns429WithRetryAfterAndGenericMessage()
    {
        _h.EmailVerificationService.ResendAsync(Arg.Any<long>(), Arg.Any<CancellationToken>()).ThrowsAsync(new VerificationResendTooSoonException(30));
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/resend-verification", subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        response.Headers.GetValues("Retry-After").Should().Equal("30");
        var body = await JsonAsync(response);
        body.GetProperty("title").GetString().Should().Be("Too Many Requests");
        body.GetProperty("detail").GetString().Should().Be("Verification email was requested too recently, please try again later");
    }

    [Fact]
    public async Task ResendVerification_userDeleted_returns404()
    {
        _h.EmailVerificationService.ResendAsync(2, Arg.Any<CancellationToken>()).ThrowsAsync(new UserNotFoundException(2));
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/resend-verification", subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---------- login: silinme bekleyen hesap ----------

    [Fact]
    public async Task Login_pendingDeletion_returns403WithCodeAndPurgeDate()
    {
        _h.AuthService.LoginAsync(Arg.Any<LoginRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new AccountPendingDeletionException(DateTimeOffset.Parse("2027-01-04T12:00:00Z")));
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/login", LoginJson));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = await JsonAsync(response);
        body.GetProperty("code").GetString().Should().Be("ACCOUNT_PENDING_DELETION");
        body.GetProperty("purgeAt").GetString().Should().Be("2027-01-04T12:00:00Z");
    }

    // ---------- restore (Bearer yok, herkese açık) ----------

    [Fact]
    public async Task Restore_validCredentials_returns204WithoutToken()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/restore", LoginJson));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();
        await _h.AuthService.Received(1).RestoreAccountAsync(new LoginRequest("ali@example.com", "cok-uzun-bir-sifre-123"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Restore_badCredentials_returns401()
    {
        _h.AuthService.RestoreAccountAsync(Arg.Any<LoginRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(new BadCredentialsException());
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/restore",
            "{\"email\":\"ali@example.com\",\"password\":\"yanlis-sifre-123456\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await JsonAsync(response)).GetProperty("detail").GetString().Should().Be("Invalid email or password");
    }

    // ---------- change-password ----------

    [Fact]
    public async Task ChangePassword_withoutToken_returns401AndDoesNotCallService()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/change-password", ChangePasswordJson));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task ChangePassword_validJwt_usesSubjectAsUserIdAndReturns204()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/change-password",
            "{\"currentPassword\":\"eski-cok-uzun-sifre-1\",\"newPassword\":\"yeni-cok-uzun-sifre-2\",\"userId\":99}", subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await _h.AuthService.Received(1).ChangePasswordAsync(2,
            new ChangePasswordRequest("eski-cok-uzun-sifre-1", null, "yeni-cok-uzun-sifre-2"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePassword_newPasswordTooShort_returns400AndDoesNotCallService()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/change-password",
            "{\"currentPassword\":\"eski-cok-uzun-sifre-1\",\"newPassword\":\"kisa\"}", subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonAsync(response)).GetProperty("errors").GetProperty("newPassword")[0].GetString()
            .Should().Be("Password must be between 15 and 72 characters");
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task ChangePassword_wrongCurrentPassword_returns400NotUnauthorized()
    {
        _h.AuthService.ChangePasswordAsync(Arg.Any<long>(), Arg.Any<ChangePasswordRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidCurrentPasswordException());
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/change-password",
            "{\"currentPassword\":\"yanlis-sifre-123456\",\"newPassword\":\"yeni-cok-uzun-sifre-2\"}", subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonAsync(response)).GetProperty("code").GetString().Should().Be("INVALID_CURRENT_PASSWORD");
    }

    // ---------- delete-account ----------

    [Fact]
    public async Task DeleteAccount_withoutToken_returns401AndDoesNotCallService()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/delete-account", "{\"currentPassword\":\"cok-uzun-bir-sifre-123\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteAccount_validJwt_usesSubjectAsUserIdAndReturns204()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/delete-account", "{\"currentPassword\":\"cok-uzun-bir-sifre-123\"}", subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await _h.AuthService.Received(1).RequestAccountDeletionAsync(2, new ConfirmPasswordRequest("cok-uzun-bir-sifre-123", null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteAccount_missingPassword_returns400()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/delete-account", "{}", subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    // ---------- change-email ----------

    [Fact]
    public async Task ChangeEmail_withoutToken_returns401AndDoesNotCallService()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/change-email", ChangeEmailJson));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task ChangeEmail_validJwt_usesSubjectAsUserIdAndReturns204()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/change-email", ChangeEmailJson, subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await _h.AuthService.Received(1).ChangeEmailAsync(2,
            new ChangeEmailRequest("cok-uzun-bir-sifre-123", null, "yeni@example.com"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangeEmail_invalidEmailFormat_returns400()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/change-email",
            "{\"currentPassword\":\"cok-uzun-bir-sifre-123\",\"newEmail\":\"bu-bir-email-degil\"}", subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonAsync(response)).GetProperty("errors").GetProperty("newEmail")[0].GetString().Should().Be("Email format is invalid");
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task ChangeEmail_emailTaken_returns409()
    {
        _h.AuthService.ChangeEmailAsync(Arg.Any<long>(), Arg.Any<ChangeEmailRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new EmailAlreadyExistsException("yeni@example.com"));
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/change-email", ChangeEmailJson, subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task ChangeEmail_unverifiedUser_returns403WithCode()
    {
        _h.AuthService.ChangeEmailAsync(Arg.Any<long>(), Arg.Any<ChangeEmailRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new EmailNotVerifiedException());
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/change-email", ChangeEmailJson, subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await JsonAsync(response)).GetProperty("code").GetString().Should().Be("EMAIL_NOT_VERIFIED");
    }

    // ---------- login: refresh token cookie'de, gövdede DEĞİL ----------

    [Fact]
    public async Task Login_success_returnsAccessTokenInBodyAndRefreshTokenOnlyInHttpOnlyCookie()
    {
        _h.AuthService.LoginAsync(Arg.Any<LoginRequest>(), Arg.Any<CancellationToken>()).Returns(Session("access-jwt", "raw-refresh"));
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/login", LoginJson));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        var body = await JsonAsync(response);
        body.GetProperty("accessToken").GetString().Should().Be("access-jwt");
        body.GetProperty("tokenType").GetString().Should().Be("Bearer");
        body.GetProperty("expiresIn").GetInt64().Should().Be(300);
        body.TryGetProperty("refreshToken", out _).Should().BeFalse();
        response.Headers.GetValues("Set-Cookie").Should().ContainSingle().Which.Should().Be(RawRefreshCookie);
        await _h.AuthService.Received(1).LoginAsync(new LoginRequest("ali@example.com", "cok-uzun-bir-sifre-123"), Arg.Any<CancellationToken>());
    }

    // ---------- refresh ----------

    [Fact]
    public async Task Refresh_withoutCsrfHeader_returns403AndDoesNotCallService()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/refresh", cookie: "refresh_token=raw-refresh"));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = await JsonAsync(response);
        body.GetProperty("title").GetString().Should().Be("Forbidden");
        body.GetProperty("detail").GetString().Should().Be("You do not have permission to access this resource");
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Refresh_validCookie_returnsNewAccessTokenAndRotatedCookie()
    {
        _h.AuthService.RefreshAsync("old-refresh", Arg.Any<CancellationToken>()).Returns(RefreshResult.Rotated(Session("new-access", "new-refresh")));
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/refresh", cookie: "refresh_token=old-refresh", requestedWith: "FinSight"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await JsonAsync(response)).GetProperty("accessToken").GetString().Should().Be("new-access");
        response.Headers.GetValues("Set-Cookie").Should().ContainSingle().Which.Should().StartWith("refresh_token=new-refresh; Path=/api/auth;");
    }

    [Fact]
    public async Task Refresh_invalidToken_returns401ClearsCookieAndGivesCode()
    {
        _h.AuthService.RefreshAsync("bad", Arg.Any<CancellationToken>()).Returns(RefreshResult.Invalid);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/refresh", cookie: "refresh_token=bad", requestedWith: "FinSight"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"Refresh token is missing, invalid or expired\",\"status\":401,\"title\":\"Unauthorized\","
            + "\"code\":\"REFRESH_TOKEN_INVALID\"}");
        response.Headers.GetValues("Set-Cookie").Should().ContainSingle().Which.Should().Be(ClearedCookie);
        // Java refresh 401'inde WWW-Authenticate yok (ResponseEntity gövdesi), cookie temizleme var
        response.Headers.Contains("WWW-Authenticate").Should().BeFalse();
    }

    [Fact]
    public async Task Refresh_lostTheRace_returnsTheSame401BodyButDoesNotTouchTheCookie()
    {
        // Opus bulgusu 9: kaybeden istek geçerli bir istemcidir; cookie'yi silmek kazananın yeni cookie'sini ezerdi
        _h.AuthService.RefreshAsync("dup", Arg.Any<CancellationToken>()).Returns(RefreshResult.LostRace);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/refresh", cookie: "refresh_token=dup", requestedWith: "FinSight"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"Refresh token is missing, invalid or expired\",\"status\":401,\"title\":\"Unauthorized\","
            + "\"code\":\"REFRESH_TOKEN_INVALID\"}");
        response.Headers.Contains("Set-Cookie").Should().BeFalse();
        response.Headers.Contains("WWW-Authenticate").Should().BeFalse();
    }

    [Fact]
    public async Task Refresh_noCookie_returns401()
    {
        _h.AuthService.RefreshAsync(null, Arg.Any<CancellationToken>()).Returns(RefreshResult.Invalid);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/refresh", requestedWith: "FinSight"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await _h.AuthService.Received(1).RefreshAsync(null, Arg.Any<CancellationToken>());
    }

    // ---------- logout / logout-all ----------

    [Fact]
    public async Task Logout_withCookie_revokesSessionAndClearsCookieWithoutBearer()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/logout", cookie: "refresh_token=raw-refresh", requestedWith: "FinSight"));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.Headers.GetValues("Set-Cookie").Should().ContainSingle().Which.Should().Be(ClearedCookie);
        await _h.AuthService.Received(1).LogoutAsync("raw-refresh", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Logout_withoutCsrfHeader_returns403AndRevokesNothing()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/logout", cookie: "refresh_token=raw-refresh"));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task LogoutAll_withoutToken_returns401()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/logout-all"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task LogoutAll_validJwt_revokesAllSessionsOfSubjectAndClearsCookie()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/logout-all", subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var cookie = response.Headers.GetValues("Set-Cookie").Should().ContainSingle().Which;
        cookie.Should().NotContain("raw");
        cookie.Should().Be(ClearedCookie);
        await _h.AuthService.Received(1).LogoutAllAsync(2, Arg.Any<CancellationToken>());
    }

    // ---------- Google ile giriş ----------

    [Fact]
    public async Task Google_validToken_returnsAccessTokenInBodyAndRefreshTokenInCookie_withoutBearer()
    {
        _h.GoogleAuthService.LoginAsync(new GoogleLoginRequest("google-id-token"), Arg.Any<CancellationToken>()).Returns(Session("access-jwt", "raw-refresh"));
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/google", "{\"idToken\":\"google-id-token\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await JsonAsync(response)).GetProperty("accessToken").GetString().Should().Be("access-jwt");
        response.Headers.GetValues("Set-Cookie").Should().ContainSingle().Which.Should().Be(RawRefreshCookie);
    }

    [Fact]
    public async Task Google_missingIdToken_returns400()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/google", "{}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _h.GoogleAuthService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Google_invalidToken_returns401WithCode()
    {
        _h.GoogleAuthService.LoginAsync(Arg.Any<GoogleLoginRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(new GoogleTokenInvalidException());
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/google", "{\"idToken\":\"bad\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await JsonAsync(response)).GetProperty("code").GetString().Should().Be("GOOGLE_TOKEN_INVALID");
    }

    [Fact]
    public async Task Google_notConfigured_returns503WithCode()
    {
        _h.GoogleAuthService.LoginAsync(Arg.Any<GoogleLoginRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(new GoogleSignInUnavailableException());
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/google", "{\"idToken\":\"x\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await JsonAsync(response)).GetProperty("code").GetString().Should().Be("GOOGLE_SIGN_IN_UNAVAILABLE");
    }

    [Fact]
    public async Task Google_accountPendingDeletion_returns403WithCode()
    {
        _h.GoogleAuthService.LoginAsync(Arg.Any<GoogleLoginRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new AccountPendingDeletionException(DateTimeOffset.Parse("2027-01-04T12:00:00Z")));
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/google", "{\"idToken\":\"x\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await JsonAsync(response)).GetProperty("code").GetString().Should().Be("ACCOUNT_PENDING_DELETION");
    }

    [Fact]
    public async Task GoogleRestore_returns204WithoutBearer()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/google/restore", "{\"idToken\":\"google-id-token\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await _h.GoogleAuthService.Received(1).RestoreAsync(new GoogleLoginRequest("google-id-token"), Arg.Any<CancellationToken>());
    }

    // ---------- providers + Google ile yeniden doğrulama ----------

    [Fact]
    public async Task Providers_withoutToken_returns401()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.GetAsync("/api/auth/providers");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Providers_validJwt_returnsLinkedLoginMethodsOfSubject()
    {
        _h.AuthService.LinkedProvidersAsync(2, Arg.Any<CancellationToken>()).Returns([AuthProvider.LOCAL, AuthProvider.GOOGLE]);
        await using var app = await _h.StartAsync();

        var request = JwtTestSupport.Request(HttpMethod.Get, "/api/auth/providers", app.AccessToken(2));
        var response = await app.Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var providers = (await JsonAsync(response)).GetProperty("providers");
        providers[0].GetString().Should().Be("LOCAL");
        providers[1].GetString().Should().Be("GOOGLE");
        (await response.Content.ReadAsStringAsync()).Should().Be("{\"providers\":[\"LOCAL\",\"GOOGLE\"]}");
    }

    [Fact]
    public async Task Providers_head_isAnsweredLikeGet()
    {
        _h.AuthService.LinkedProvidersAsync(2, Arg.Any<CancellationToken>()).Returns([AuthProvider.LOCAL]);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(JwtTestSupport.Request(HttpMethod.Head, "/api/auth/providers", app.AccessToken(2)));

        response.StatusCode.Should().Be(HttpStatusCode.OK);   // gövdeyi HEAD'de Kestrel keser (TestServer kesmez)
    }

    [Fact]
    public async Task DeleteAccount_withGoogleTokenInsteadOfPassword_isAccepted()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/delete-account", "{\"googleIdToken\":\"google-id-token\"}", subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await _h.AuthService.Received(1).RequestAccountDeletionAsync(2, new ConfirmPasswordRequest(null, "google-id-token"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePassword_withNeitherPasswordNorGoogleToken_returns400()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/change-password", "{\"newPassword\":\"yeni-cok-uzun-sifre-2\"}", subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonAsync(response)).GetProperty("errors").GetProperty("reauthenticationProvided")[0].GetString()
            .Should().Be("Current password or Google ID token is required");
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task ChangePassword_googleOnlyAccountSettingFirstPassword_isAccepted()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/change-password",
            "{\"googleIdToken\":\"google-id-token\",\"newPassword\":\"yeni-cok-uzun-sifre-2\"}", subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await _h.AuthService.Received(1).ChangePasswordAsync(2,
            new ChangePasswordRequest(null, "google-id-token", "yeni-cok-uzun-sifre-2"), Arg.Any<CancellationToken>());
    }

    // ================= Java'da controller testi olmayan uçlar ve ek ayrıntılar =================

    // ---------- register ----------

    [Fact]
    public async Task Register_valid_returns201WithEmailOnlyBody_withoutBearer()
    {
        _h.AuthService.RegisterAsync(Arg.Any<RegisterRequest>(), Arg.Any<CancellationToken>()).Returns(new RegisterResponse("ali@example.com"));
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/register",
            "{\"firstName\":\"Ali\",\"lastName\":\"Veli\",\"email\":\"Ali@Example.com\",\"password\":\"cok-uzun-bir-sifre-123\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        (await response.Content.ReadAsStringAsync()).Should().Be("{\"email\":\"ali@example.com\"}");
        response.Headers.Contains("Set-Cookie").Should().BeFalse();
        await _h.AuthService.Received(1).RegisterAsync(
            new RegisterRequest("Ali", "Veli", "Ali@Example.com", "cok-uzun-bir-sifre-123"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Register_passwordOver72BytesButUnder72Chars_returns400WithTheBytesMessage()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/register",
            "{\"firstName\":\"Ayşe\",\"email\":\"ayse@example.com\",\"password\":\"" + new string('ş', 40) + "\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonAsync(response)).GetProperty("errors").GetProperty("password").EnumerateArray().Select(e => e.GetString())
            .Should().Equal("Password must be at most 72 bytes");
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task ChangePassword_newPasswordOver72Bytes_returns400WithTheBytesMessage()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/change-password",
            "{\"currentPassword\":\"eski-cok-uzun-sifre-1\",\"newPassword\":\"" + new string('ş', 40) + "\"}", subject: 2));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonAsync(response)).GetProperty("errors").GetProperty("newPassword")[0].GetString().Should().Be("Password must be at most 72 bytes");
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Register_invalidBody_returns400WithAllFieldErrorsAndDoesNotCallService()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/register",
            "{\"firstName\":\" \",\"email\":\"bozuk\",\"password\":\"kisa\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await JsonAsync(response)).GetProperty("errors");
        errors.GetProperty("firstName")[0].GetString().Should().Be("First name is required");
        errors.GetProperty("email")[0].GetString().Should().Be("Email format is invalid");
        errors.GetProperty("password")[0].GetString().Should().Be("Password must be between 15 and 72 characters");
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    // Mevcut e-posta için servis sessizce aynı yanıtı döner; controller 409'a çevirecek bir istisna beklemez (e-posta sızıntısı kapalı)
    [Fact]
    public async Task Register_emailAlreadyRegistered_returnsTheSame201BodyAsANewRegistration()
    {
        _h.AuthService.RegisterAsync(Arg.Any<RegisterRequest>(), Arg.Any<CancellationToken>()).Returns(new RegisterResponse("ali@example.com"));
        await using var app = await _h.StartAsync();
        const string json = "{\"firstName\":\"Ali\",\"email\":\"ali@example.com\",\"password\":\"cok-uzun-bir-sifre-123\"}";

        var first = await app.Client.SendAsync(Post(app, "/api/auth/register", json));
        var second = await app.Client.SendAsync(Post(app, "/api/auth/register", json));

        second.StatusCode.Should().Be(HttpStatusCode.Created).And.Be(first.StatusCode);
        (await second.Content.ReadAsStringAsync()).Should().Be(await first.Content.ReadAsStringAsync());
        (await second.Content.ReadAsStringAsync()).Should().Be("{\"email\":\"ali@example.com\"}");
    }

    [Fact]
    public async Task Register_unreadableBody_returns400FailedToRead()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/register", "{bozuk json"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonAsync(response)).GetProperty("detail").GetString().Should().Be("Failed to read request");
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    // ---------- login ----------

    [Fact]
    public async Task Login_blankFields_returns400WithErrors()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/login", "{\"email\":\"\",\"password\":\"  \"}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await JsonAsync(response)).GetProperty("errors");
        errors.GetProperty("email")[0].GetString().Should().Be("Email is required");
        errors.GetProperty("password")[0].GetString().Should().Be("Password is required");
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Login_badCredentials_returns401WithoutCookie()
    {
        _h.AuthService.LoginAsync(Arg.Any<LoginRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(new BadCredentialsException());
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/login", LoginJson));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await JsonAsync(response)).GetProperty("detail").GetString().Should().Be("Invalid email or password");
        response.Headers.Contains("Set-Cookie").Should().BeFalse();
    }

    [Fact]
    public async Task Login_getMethod_isNotAnAllowedPublicEndpoint_returns401()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.GetAsync("/api/auth/login");

        // Java requestMatchers(POST, ...): GET izin listesinde değil, token'sız istek 401 alır
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task PublicEndpoint_withInvalidBearer_stillReturns401()
    {
        await using var app = await _h.StartAsync();

        var request = JwtTestSupport.Request(HttpMethod.Post, "/api/auth/login", "not-a-real-token");
        request.Content = new StringContent(LoginJson, System.Text.Encoding.UTF8, "application/json");
        var response = await app.Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Login_nonJsonContentType_returns415()
    {
        await using var app = await _h.StartAsync();
        var request = Post(app, "/api/auth/login");
        request.Content = new StringContent(LoginJson, System.Text.Encoding.UTF8, "text/plain");

        var response = await app.Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    // ---------- refresh / logout: cookie ve X-Requested-With ayrıntıları ----------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Refresh_blankCsrfHeader_returns403(string headerValue)
    {
        await using var app = await _h.StartAsync();
        var request = Post(app, "/api/auth/refresh", cookie: "refresh_token=raw-refresh");
        request.Headers.TryAddWithoutValidation("X-Requested-With", headerValue);

        var response = await app.Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _h.AuthService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Refresh_emptyCookieValue_isTreatedAsNoToken()
    {
        // ASP.NET boş değerli cookie'yi hiç sunmaz (Spring "" verirdi); servis ikisini de aynı (geçersiz) sayar
        _h.AuthService.RefreshAsync(Arg.Is<string?>(t => string.IsNullOrEmpty(t)), Arg.Any<CancellationToken>()).Returns(RefreshResult.Invalid);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/refresh", cookie: "refresh_token=", requestedWith: "FinSight"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await _h.AuthService.Received(1).RefreshAsync(Arg.Is<string?>(t => string.IsNullOrEmpty(t)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Refresh_otherCookiesAreIgnored()
    {
        _h.AuthService.RefreshAsync(null, Arg.Any<CancellationToken>()).Returns(RefreshResult.Invalid);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/refresh", cookie: "other=1; refresh_tokens=x", requestedWith: "FinSight"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await _h.AuthService.Received(1).RefreshAsync(null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Logout_withoutCookie_isIdempotentAndStillClearsCookie()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/logout", requestedWith: "FinSight"));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.Headers.GetValues("Set-Cookie").Should().ContainSingle().Which.Should().Be(ClearedCookie);
        await _h.AuthService.Received(1).LogoutAsync(null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Logout_emptyCookieValue_isTreatedAsNoTokenAndClearsCookie()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/logout", cookie: "refresh_token=", requestedWith: "x"));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await _h.AuthService.Received(1).LogoutAsync(Arg.Is<string?>(t => string.IsNullOrEmpty(t)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SessionServiceException_isNotSwallowed_andSetsNoCookie()
    {
        _h.AuthService.LoginAsync(Arg.Any<LoginRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/login", LoginJson));

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        response.Headers.Contains("Set-Cookie").Should().BeFalse();
    }

    [Fact]
    public async Task Controller_requiresForbiddenExceptionForMissingCsrfHeader()
    {
        // ForbiddenException -> 403 eşlemesi gerçekten kayıtlı mı (başka bir yol 403 üretmiyor)
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Post(app, "/api/auth/logout"));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        new ForbiddenException().Message.Should().Be("Access denied");
    }
}
