using System.Net;
using System.Text;
using System.Text.Json;
using FinSight.UnitTests.Support;

namespace FinSight.UnitTests.Errors;

public class ValidationFilterTests
{
    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    [Fact]
    public async Task ValidBody_reachesAction()
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.Client.PostAsync("/test/register",
            Json("{\"firstName\":\"Ayşe\",\"email\":\"ayse@example.com\",\"password\":\"a-very-long-password\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("{\"email\":\"ayse@example.com\"}");
    }

    [Fact]
    public async Task InvalidBody_returns400WithErrorsMapKeyedByJsonFieldNames()
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.Client.PostAsync("/test/register", Json("{\"firstName\":\" \",\"lastName\":\"\",\"email\":\"nope\",\"password\":\"short\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"One or more fields are invalid.\",\"status\":400,\"title\":\"Validation failed\"," +
            "\"errors\":{" +
            "\"firstName\":[\"First name is required\"]," +
            "\"lastName\":[\"Last name must be between 1 and 100 characters\"]," +
            "\"password\":[\"Password must be between 15 and 72 characters\"]," +
            "\"email\":[\"Email format is invalid\"]}}");   // Java HashMap sırası: firstName, lastName, password, email
    }

    [Fact]
    public async Task MissingFields_areReportedAsRequired()
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.Client.PostAsync("/test/register", Json("{}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
        errors.EnumerateObject().Select(p => p.Name).Should().Equal("firstName", "password", "email");   // Java HashMap yineleme sırası (bildirim sırası değil)
    }

    [Fact]
    public async Task FieldNames_areCaseSensitive_soPascalCaseKeysDoNotBind()
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.Client.PostAsync("/test/register",
            Json("{\"FirstName\":\"Ayşe\",\"Email\":\"ayse@example.com\",\"Password\":\"a-very-long-password\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AssertTrue_failure_isKeyedWithoutIsPrefix()
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.Client.PostAsync("/test/reauth", Json("{\"currentPassword\":\"  \"}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain(
            "\"errors\":{\"reauthenticationProvided\":[\"Current password or Google ID token is required\"]}");
    }

    [Fact]
    public async Task AssertTrue_satisfiedByGoogleToken_passes()
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.Client.PostAsync("/test/reauth", Json("{\"googleIdToken\":\"abc\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
