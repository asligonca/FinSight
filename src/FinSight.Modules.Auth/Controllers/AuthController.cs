using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.Auth.Services;
using FinSight.SharedKernel.Errors;
using FinSight.SharedKernel.Security;
using FinSight.SharedKernel.Text;
using FinSight.SharedKernel.Validation;
using FinSight.SharedKernel.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace FinSight.Modules.Auth.Controllers;

// Java AuthController. Yollar, durum kodları, cookie ve başlıklar birebir. Kimlik SADECE imzalı token'dan (ICurrentUser) gelir;
// controller DbContext/repository'ye dokunmaz, yalnız servis arayüzlerini çağırır. Hangi uçların Bearer'sız açık olduğu
// Api'deki PublicEndpoints tablosunda (Java SecurityConfig) tutulur.
[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    IAuthService authService,
    IGoogleAuthService googleAuthService,
    IEmailVerificationService emailVerificationService,
    RefreshCookieFactory refreshCookieFactory,
    ICurrentUser currentUser) : ControllerBase
{
    private const string RequestedWithHeader = "X-Requested-With";

    [HttpPost("register")]
    public async Task<ActionResult<RegisterResponse>> Register([FromBody] RegisterRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await authService.RegisterAsync(request, cancellationToken));

    // Access token gövdede, refresh token httpOnly cookie'de
    [HttpPost("login")]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
        => SessionResponse(await authService.LoginAsync(request, cancellationToken));

    // Google ile giriş/kayıt: frontend Google'dan aldığı ID token'ı gönderir. Sonuç şifreli girişle AYNI (gövde + cookie).
    // Google yapılandırılmamışsa 503
    [HttpPost("google")]
    public async Task<ActionResult<LoginResponse>> Google([FromBody] GoogleLoginRequest request, CancellationToken cancellationToken)
        => SessionResponse(await googleAuthService.LoginAsync(request, cancellationToken));

    // Silinme bekleyen hesabı Google ile geri alır (Bearer yok, şifresiz hesaplar /restore'u kullanamaz)
    [HttpPost("google/restore")]
    public async Task<IActionResult> GoogleRestore([FromBody] GoogleLoginRequest request, CancellationToken cancellationToken)
    {
        await googleAuthService.RestoreAsync(request, cancellationToken);
        return NoContent();
    }

    // Bağlı giriş yöntemleri: hassas işlemde şifre mi Google token'ı mı isteneceğini frontend buradan öğrenir
    [AcceptVerbs("GET", "HEAD", Route = "providers")]
    public async Task<ActionResult<ProvidersResponse>> Providers(CancellationToken cancellationToken)
        => new ProvidersResponse(await authService.LinkedProvidersAsync(currentUser.UserId, cancellationToken));

    // Cookie'deki refresh token ile yenileme (rotation). Bearer YOK: access token'ın süresi dolmuş olabilir.
    // X-Requested-With zorunlu: özel header cross-site formla/img ile gönderilemez (CSRF savunması, SameSite'a ek)
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        RequireCsrfHeader();

        var result = await authService.RefreshAsync(RefreshTokenFromCookie(), cancellationToken);
        if (result.Session is not { } session)
        {
            var problem = new ProblemResponse(401, "Unauthorized", "Refresh token is missing, invalid or expired")
                .WithProperty("code", "REFRESH_TOKEN_INVALID");
            // Geçersiz cookie'yi de temizle: tarayıcı her seferinde ölü token göndermesin. Yarışı KAYBEDEN istek hariç: o, aynı
            // token'ı eşzamanlı gönderen geçerli bir istemcidir (iki sekme); silmek kazananın yeni cookie'sini ezerdi
            return new ProblemActionResult(result.Outcome == RefreshOutcome.LostRace
                ? problem
                : problem.WithHeader("Set-Cookie", refreshCookieFactory.Clear().ToSetCookieHeader()));
        }
        return SessionResponse(session).Result!;
    }

    // Bu cihazdan çıkış. Bearer gerekmez (access token süresi dolmuş olabilir), cookie yeter
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        RequireCsrfHeader();
        await authService.LogoutAsync(RefreshTokenFromCookie(), cancellationToken);
        return ClearCookieResponse();
    }

    // Tüm cihazlardan çıkış: Bearer şart, userId token'dan
    [HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll(CancellationToken cancellationToken)
    {
        await authService.LogoutAllAsync(currentUser.UserId, cancellationToken);
        return ClearCookieResponse();
    }

    // Silinme bekleyen hesabı geri alır. Bearer YOK (login 403 verdiği için token alınamaz): email + şifre ile doğrulanır
    [HttpPost("restore")]
    public async Task<IActionResult> Restore([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        await authService.RestoreAccountAsync(request, cancellationToken);
        return NoContent();
    }

    // Aşağıdaki hassas işlemlerde de userId SADECE token'ın sub'ından gelir, ayrıca mevcut şifre ister
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        await authService.ChangePasswordAsync(currentUser.UserId, request, cancellationToken);
        return NoContent();
    }

    // Giriş adresi hemen değişmez: yeni adrese doğrulama maili gider, GET /api/users/me'de pendingEmail olarak görünür
    [HttpPost("change-email")]
    public async Task<IActionResult> ChangeEmail([FromBody] ChangeEmailRequest request, CancellationToken cancellationToken)
    {
        await authService.ChangeEmailAsync(currentUser.UserId, request, cancellationToken);
        return NoContent();
    }

    [HttpPost("delete-account")]
    public async Task<IActionResult> DeleteAccount([FromBody] ConfirmPasswordRequest request, CancellationToken cancellationToken)
    {
        await authService.RequestAccountDeletionAsync(currentUser.UserId, request, cancellationToken);
        return NoContent();
    }

    // Bearer şart (allowlist'te yok). userId HER ZAMAN token'ın sub'ından gelir, gövdeden/URL'den asla (IDOR)
    [HttpPost("resend-verification")]
    public async Task<ActionResult<ResendVerificationResponse>> ResendVerification(CancellationToken cancellationToken)
        => new ResendVerificationResponse(await emailVerificationService.ResendAsync(currentUser.UserId, cancellationToken));

    private ActionResult<LoginResponse> SessionResponse(AuthSession session)
    {
        Response.Headers.Append("Set-Cookie", refreshCookieFactory.Create(session.RefreshToken).ToSetCookieHeader());
        return Ok(new LoginResponse(session.AccessToken, "Bearer", session.ExpiresIn));
    }

    private NoContentResult ClearCookieResponse()
    {
        Response.Headers.Append("Set-Cookie", refreshCookieFactory.Clear().ToSetCookieHeader());
        return NoContent();
    }

    // Java @CookieValue(required=false): cookie yoksa null, boş değerliyse "" (servis ikisini de geçersiz sayar)
    private string? RefreshTokenFromCookie()
        => Request.Cookies.TryGetValue(RefreshCookieFactory.CookieName, out var value) ? value : null;

    // Java requireCsrfHeader: başlık yok ya da boşsa AccessDeniedException -> 403
    private void RequireCsrfHeader()
    {
        var values = Request.Headers[RequestedWithHeader];
        // Spring çok değerli başlığı "," ile birleştirir (StringValues.ToString da öyle)
        if (values.Count == 0 || JavaString.IsBlank(values.ToString()))
        {
            throw new ForbiddenException("Missing X-Requested-With header");
        }
    }
}
