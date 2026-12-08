using System.Net;
using System.Text;
using System.Text.Json;
using FinSight.SharedKernel.Errors;
using FinSight.UnitTests.Support;
using Microsoft.Extensions.Time.Testing;

namespace FinSight.UnitTests.Errors;

public class ProblemDetailsMiddlewareTests
{
    private static StringContent Json(string body, string mediaType = "application/json") => new(body, Encoding.UTF8, mediaType);

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    // ---- okunamayan gövde ----

    [Theory]
    [InlineData("{not json")]
    [InlineData("")]
    [InlineData("[1,2]")]
    [InlineData("\"just a string\"")]
    public async Task UnreadableBody_returns400FailedToReadRequest(string body)
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.Client.PostAsync("/test/register", Json(body));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Bad Request\",\"status\":400,\"detail\":\"Failed to read request\",\"instance\":\"/test/register\"}");
    }

    [Fact]
    public async Task UnreadableBody_wrongFieldType_returns400()
    {
        await using var app = await TestApp.StartAsync();

        // birthday geçersiz tarih -> Jackson DateTimeParseException -> HttpMessageNotReadable
        var response = await app.Client.PostAsync("/test/json", Json("{\"birthday\":\"31/12/1990\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadAsync(response)).GetProperty("detail").GetString().Should().Be("Failed to read request");
    }

    // ---- 405 / 415 / 404 ----

    [Fact]
    public async Task MethodNotSupported_returns405WithAllowHeader()
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.Client.GetAsync("/test/register");

        response.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Method Not Allowed\",\"status\":405,\"detail\":\"Method 'GET' is not supported.\",\"instance\":\"/test/register\"}");
        response.Content.Headers.Allow.Should().Contain("POST");
    }

    [Fact]
    public async Task UnsupportedMediaType_returns415WithAcceptHeader()
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.Client.PostAsync("/test/register", Json("email=a", "text/plain"));

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        (await ReadAsync(response)).GetProperty("detail").GetString().Should().Be("Content-Type 'text/plain; charset=utf-8' is not supported.");
        response.Headers.NonValidated["Accept"].ToString().Should().Be("application/json, application/*+json");
        (await ReadAsync(response)).GetProperty("title").GetString().Should().Be("Unsupported Media Type");
    }

    [Fact]
    public async Task UnsupportedMediaType_missingContentType_reportsOctetStream()
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.Client.PostAsync("/test/register", new ByteArrayContent([1, 2, 3]));
        response.Content.Headers.ContentType = null;
        var again = await app.Client.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/test/register") { Content = new ByteArrayContent([1]) });

        again.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        (await ReadAsync(again)).GetProperty("detail").GetString().Should().Be("Content-Type 'application/octet-stream' is not supported.");
    }

    [Fact]
    public async Task UnknownPath_returns404NoStaticResource()
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.Client.GetAsync("/api/does/not/exist");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Not Found\",\"status\":404,\"detail\":\"No static resource api/does/not/exist.\",\"instance\":\"/api/does/not/exist\"}");
    }

    [Fact]
    public async Task SuccessfulEmptyResponse_isNotRewritten()
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.Client.GetAsync("/test/empty");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();
    }

    // ---- yakalanmayan hata: Spring Boot /error biçimi ----

    [Fact]
    public async Task UncaughtException_returnsSpringBootErrorBodyWithoutLeakingDetails()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 3, 4, 5, 6, 7, 89, TimeSpan.Zero));
        await using var app = await TestApp.StartAsync(timeProvider: clock);

        var response = await app.Client.GetAsync("/test/boom");

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Be("{\"timestamp\":\"2026-03-04T05:06:07.089+00:00\",\"status\":500,\"error\":\"Internal Server Error\",\"path\":\"/test/boom\"}");
        body.Should().NotContain("hunter2").And.NotContain("secret");
    }

    // ---- exception -> ProblemDetail kayıt defteri ----

    [Fact]
    public async Task RegisteredException_isMappedToItsProblemDetail()
    {
        await using var app = await TestApp.StartAsync(s => s.AddSampleMappings());

        var response = await app.Client.GetAsync("/test/conflict");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Sample Conflict\",\"status\":409,\"detail\":\"Sample already exists\",\"instance\":\"/test/conflict\",\"code\":\"SAMPLE_CONFLICT\"}");
    }

    [Fact]
    public async Task ForbiddenException_mappingRegisteredByApi_isCoveredInIntegrationTests_andUnmappedHereFallsBackTo500()
    {
        // SharedKernel ForbiddenException'ı tanır ama eşlemesini Api kaydeder (modül/çerçeve bilgisi Api'dedir): burada eşleme yok
        await using var app = await TestApp.StartAsync();

        var response = await app.Client.GetAsync("/test/forbidden");

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task ForbiddenException_withApiMapping_returns403()
    {
        await using var app = await TestApp.StartAsync(s => FinSight.Api.Errors.FrameworkErrorMappings.AddFrameworkErrorMappings(s));

        var response = await app.Client.GetAsync("/test/forbidden");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Forbidden\",\"status\":403,\"detail\":\"You do not have permission to access this resource\",\"instance\":\"/test/forbidden\"}");
    }

    [Fact]
    public void Registry_nearestExceptionTypeWins_likeSpringHandlerResolution()
    {
        var registry = new ExceptionProblemRegistry();
        registry.Register<Exception>(_ => new ProblemResponse(401, "Unauthorized", "generic"));
        registry.Register<ArgumentException>(_ => new ProblemResponse(400, "Bad", "argument"));

        registry.TryMap(new ArgumentNullException("x"), out var derived).Should().BeTrue();
        registry.TryMap(new InvalidOperationException(), out var other).Should().BeTrue();

        derived.Detail.Should().Be("argument");     // ArgumentNullException -> ArgumentException (en yakın)
        other.Detail.Should().Be("generic");
    }

    [Fact]
    public void Registry_unregisteredException_isNotMapped()
    {
        new ExceptionProblemRegistry().TryMap(new InvalidOperationException(), out _).Should().BeFalse();
    }
}
