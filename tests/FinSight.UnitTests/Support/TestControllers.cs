using FinSight.SharedKernel.Validation;
using FinSight.SharedKernel.Web;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json.Serialization;

namespace FinSight.UnitTests.Support;

// Java RegisterRequest / ChangeEmailRequest ile aynı kısıt kümesi
public sealed record SampleRegisterRequest(
    [property: NotBlank("First name is required")]
    [property: Size("First name must be at most 100 characters", Max = 100)]
    string? FirstName,
    [property: Size("Last name must be between 1 and 100 characters", Min = 1, Max = 100)]
    string? LastName,
    [property: NotBlank("Email is required")]
    [property: Email("Email format is invalid")]
    [property: Size("Email must be at most 255 characters", Max = 255)]
    string? Email,
    [property: NotBlank("Password is required")]
    [property: Size("Password must be between 15 and 72 characters", Min = 15, Max = 72)]
    string? Password);

public sealed record SampleStrictRequest(
    [property: NotBlank("First name is required")]
    string FirstName,
    [property: NotBlank("Email is required")]
    string Email);

public sealed record SampleReauthRequest(string? CurrentPassword, string? GoogleIdToken)
{
    [JsonIgnore]
    [AssertTrue("Current password or Google ID token is required")]
    public bool ReauthenticationProvided => !JavaStringBlank(CurrentPassword) || !JavaStringBlank(GoogleIdToken);

    private static bool JavaStringBlank(string? v) => v is null || FinSight.SharedKernel.Text.JavaString.IsBlank(v);
}

public enum SampleKind
{
    LOCAL,
    GOOGLE,
}

public sealed record SampleJsonBody(string? Name, int? Count, DateOnly? Birthday, DateTimeOffset? At, SampleKind? Kind, string? Nothing);

[ApiController]
[Route("test")]
public sealed class TestController : ControllerBase
{
    [HttpPost("register")]
    public IActionResult Register([FromBody] SampleRegisterRequest request) => Ok(new { request.Email });

    [HttpPost("reauth")]
    public IActionResult Reauth([FromBody] SampleReauthRequest request) => Ok();

    [HttpPost("json")]
    public IActionResult Json([FromBody] SampleJsonBody body) => Ok(body);

    [HttpGet("instant")]
    public IActionResult Instant([FromQuery] long nanos) => Ok(new { at = DateTimeOffset.UnixEpoch.AddTicks(nanos / 100) });

    [HttpGet("boom")]
    public IActionResult Boom() => throw new InvalidOperationException("secret internal detail: password=hunter2");

    [HttpGet("forbidden")]
    public IActionResult Forbidden() => throw new ForbiddenException();

    [HttpGet("conflict")]
    public IActionResult Conflict2() => throw new SampleConflictException("x");

    [HttpPatch("multi")]
    public IActionResult MultiPatch([FromBody] SampleJsonBody body) => Ok(body);

    [HttpGet("multi")]
    public IActionResult MultiGet() => Ok();

    // Doğrulama sayfası gibi kendi Cache-Control'ünü koyan yanıt: Spring Pragma/Expires yazmaz
    [HttpGet("nostore")]
    public IActionResult NoStore()
    {
        Response.Headers.CacheControl = "no-store";
        return Ok();
    }

    // Gerçek DTO'lar null olmayan tiptedir: eksik alan okunamayan gövde DEĞİL, @NotBlank hatasıdır
    [HttpPost("strict")]
    public IActionResult Strict([FromBody] SampleStrictRequest request) => Ok(new { request.Email });

    [HttpGet("empty")]
    public IActionResult NoBody() => NoContent();
}
