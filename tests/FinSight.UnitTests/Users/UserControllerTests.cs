using System.Net;
using System.Text;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.User;
using FinSight.Modules.User.Dtos;
using FinSight.Modules.User.Exceptions;
using FinSight.Modules.User.Services;
using FinSight.UnitTests.Support;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FinSight.UnitTests.Users;

// Java UserControllerTest (MockMvc -> TestServer). Gerçek: controller + ProfilePatchParser + doğrulama filtresi + hata eşleme hattı.
// Servis NSubstitute dublörü. Kimlik: GERÇEK JWT hattı (JwtService ile imzalı Bearer token -> JwtBearer -> FallbackPolicy -> ICurrentUser);
// Java'daki jwt().subject("2") post-processor'ünün karşılığı gerçek imzalı token'dır.
public class UserControllerTests
{
    private static readonly DateTimeOffset CreatedAt = DateTimeOffset.Parse("2026-12-05T21:03:38Z");

    private static readonly UserProfile Updated = new(2, "Fatma", null, "mehmet@example.com", null,
        "+905551234567", null, false, CreatedAt);

    private readonly IUserService _userService = Substitute.For<IUserService>();

    private Task<TestApp> StartAsync() => JwtTestSupport.StartAsync(services =>
    {
        services.AddUserWebServices();
        services.AddSingleton(_userService);
    });

    // Token, uygulamayla aynı sabit saat ve aynı JWT_SECRET ile üretilir; subject null ise Authorization başlığı yok
    private static string TokenFor(string subject)
        => new JwtService(JwtTestSupport.Settings().Jwt, TestClock.Create(JwtTestSupport.Now)).GenerateAccessToken(long.Parse(subject), true);

    private static HttpRequestMessage Request(HttpMethod method, string json, string? subject = "2", string contentType = "application/json")
    {
        var request = new HttpRequestMessage(method, "/api/users/me");
        if (subject is not null)
        {
            request.WithBearer(TokenFor(subject));
        }
        request.Content = new StringContent(json, Encoding.UTF8, contentType);
        return request;
    }

    private static HttpRequestMessage Get(string? subject = "2")
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/users/me");
        if (subject is not null)
        {
            request.WithBearer(TokenFor(subject));
        }
        return request;
    }

    [Fact]
    public async Task Me_withAuthenticatedUser_returnsOwnProfile()
    {
        var profile = new UserProfile(2, "Mehmet", null, "mehmet@example.com", "mehmet.yeni@example.com", null, null, false, CreatedAt);
        _userService.GetProfileAsync(2, Arg.Any<CancellationToken>()).Returns(profile);
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Get());

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        // JSON biçimi Java record'uyla birebir: alan sırası, null yazılır, tarih ISO_INSTANT
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"id\":2,\"firstName\":\"Mehmet\",\"lastName\":null,\"email\":\"mehmet@example.com\",\"pendingEmail\":\"mehmet.yeni@example.com\","
            + "\"phone\":null,\"birthday\":null,\"emailVerified\":false,\"createdAt\":\"2026-12-05T21:03:38Z\"}");
    }

    // Spring GET eşlemesi HEAD'i de karşılar (Java ölçümü: HEAD /api/users/me -> 200); ASP.NET'te [AcceptVerbs("GET", "HEAD")] gerekir
    [Fact]
    public async Task Me_head_isAnsweredLikeGet_withEmptyBody()
    {
        _userService.GetProfileAsync(2, Arg.Any<CancellationToken>())
            .Returns(new UserProfile(2, "Mehmet", null, "mehmet@example.com", null, null, null, false, CreatedAt));
        await using var app = await StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Head, "/api/users/me").WithBearer(TokenFor("2"));

        var response = await app.Client.SendAsync(request);

        // Gövdeyi HEAD'de Kestrel keser (TestServer kesmez): burada yönlendirmenin HEAD'i GET eylemine verdiği doğrulanır
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // Java me_withoutToken_returns401ProblemDetail
    [Fact]
    public async Task Me_withoutToken_returns401ProblemDetail()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Get(subject: null));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().Should().Be("Bearer");
        System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("title").GetString().Should().Be("Unauthorized");
        await _userService.DidNotReceiveWithAnyArgs().GetProfileAsync(default, default);
    }

    // Java me_withInvalidToken_returns401WithoutLeakingReason
    [Fact]
    public async Task Me_withInvalidToken_returns401WithoutLeakingReason()
    {
        await using var app = await StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/users/me");
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer not-a-real-token");

        var response = await app.Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().Should().Be("Bearer");
        System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("detail").GetString()
            .Should().Be("Authentication required: token is missing, invalid or expired");
    }

    // Java patchMe_withoutToken_returns401AndTouchesNothing
    [Fact]
    public async Task PatchMe_withoutToken_returns401AndTouchesNothing()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Patch, "{\"firstName\":\"Fatma\"}", subject: null));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        _userService.ReceivedCalls().Should().BeEmpty();   // Mockito verifyNoInteractions(userService)
    }

    [Fact]
    public async Task Me_serializesBirthdayAsIsoDate()
    {
        var profile = new UserProfile(2, "Mehmet", "Kaya", "m@example.com", null, "+905551234567", new DateOnly(1995, 4, 20), true, CreatedAt);
        _userService.GetProfileAsync(2, Arg.Any<CancellationToken>()).Returns(profile);
        await using var app = await StartAsync();

        var body = await (await app.Client.SendAsync(Get())).Content.ReadAsStringAsync();

        body.Should().Contain("\"birthday\":\"1995-04-20\"").And.Contain("\"emailVerified\":true");
    }

    [Fact]
    public async Task Me_takesTheUserIdOnlyFromTheTokenSubject()
    {
        _userService.GetProfileAsync(Arg.Any<long>(), Arg.Any<CancellationToken>()).Returns(Updated);
        await using var app = await StartAsync();

        // URL'deki id başkasını işaret etse de kimlik yalnız 'sub'dan gelir
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/users/me?id=99&userId=99");
        request.WithBearer(TokenFor("5"));
        await app.Client.SendAsync(request);

        await _userService.Received(1).GetProfileAsync(5, Arg.Any<CancellationToken>());
        await _userService.DidNotReceive().GetProfileAsync(99, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Me_userNoLongerExists_returns404ProblemDetail()
    {
        _userService.GetProfileAsync(2, Arg.Any<CancellationToken>()).ThrowsAsync(new UserNotFoundException(2));
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Get());

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"User not found\",\"status\":404,\"title\":\"Not Found\"}");
    }

    // ---------- PATCH /me ----------

    [Fact]
    public async Task PatchMe_validBody_updatesCallersOwnProfileAndReturnsIt()
    {
        ProfileUpdate? captured = null;
        _userService.UpdateProfileAsync(2, Arg.Do<ProfileUpdate>(u => captured = u), Arg.Any<CancellationToken>()).Returns(Updated);
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Patch, "{\"firstName\":\"Fatma\",\"phone\":\"+905551234567\",\"lastName\":null}"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("\"firstName\":\"Fatma\"");
        captured.Should().NotBeNull();
        captured!.FirstName!.Value.Should().Be("Fatma");
        captured.Phone!.Value.Should().Be("+905551234567");
        captured.LastName!.Value.Should().BeNull();   // null gönderildi = temizle
        captured.Birthday.Should().BeNull();          // gönderilmedi = dokunma
    }

    [Fact]
    public async Task PatchMe_emailInBody_returns400AndDoesNotUpdate()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Patch, "{\"email\":\"hacker@example.com\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"One or more fields are invalid.\",\"status\":400,\"title\":\"Validation failed\","
            + "\"errors\":{\"email\":[\"Field is unknown or cannot be updated here\"]}}");
        _userService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task PatchMe_invalidPhone_returns400WithFieldErrors()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Patch, "{\"phone\":\"123\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("\"errors\":{\"phone\":[\"Phone must be in E.164 format, e.g. +905551234567\"]}");
    }

    [Fact]
    public async Task PatchMe_phoneTaken_returns409WithCode()
    {
        _userService.UpdateProfileAsync(2, Arg.Any<ProfileUpdate>(), Arg.Any<CancellationToken>()).ThrowsAsync(new PhoneAlreadyExistsException());
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Patch, "{\"phone\":\"+905551234567\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"Phone already exists\",\"status\":409,\"title\":\"Phone Conflict\","
            + "\"code\":\"PHONE_ALREADY_EXISTS\"}");
    }

    [Fact]
    public async Task PatchMe_notAJsonObject_returns400()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Patch, "[1,2,3]"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("\"detail\":\"Failed to read request\"");
        _userService.ReceivedCalls().Should().BeEmpty();
    }

    // ---------- Java testinde olmayan ek web davranışları ----------

    [Theory]
    [InlineData("")]
    [InlineData("{\"firstName\":")]
    [InlineData("null")]
    [InlineData("\"text\"")]
    public async Task PatchMe_unreadableOrNonObjectBody_returns400FailedToRead(string json)
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Patch, json));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("\"detail\":\"Failed to read request\"");
        _userService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task PatchMe_nonJsonContentType_returns415()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Patch, "{\"firstName\":\"Fatma\"}", contentType: "text/plain"));

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        _userService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task PatchMe_duplicateKeys_lastValueIsUsed()
    {
        ProfileUpdate? captured = null;
        _userService.UpdateProfileAsync(2, Arg.Do<ProfileUpdate>(u => captured = u), Arg.Any<CancellationToken>()).Returns(Updated);
        await using var app = await StartAsync();

        await app.Client.SendAsync(Request(HttpMethod.Patch, "{\"firstName\":\"A\",\"firstName\":\"B\"}"));

        captured!.FirstName!.Value.Should().Be("B");
    }

    [Fact]
    public async Task PatchMe_birthdayIsValidatedAgainstTheClock()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(Request(HttpMethod.Patch, "{\"birthday\":\"2026-12-07\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("\"birthday\":[\"Birthday must be in the past\"]");
    }
}
