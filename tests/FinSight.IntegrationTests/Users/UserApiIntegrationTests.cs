using System.Net;
using System.Text;
using System.Text.Json;
using FinSight.IntegrationTests.Support;
using FinSight.Modules.Auth.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.IntegrationTests.Users;

// Gerçek Program + gerçek PostgreSQL + gerçek UserService + controller + GERÇEK JWT hattı: istekler uygulamanın kendi JwtService'iyle
// imzalanmış Bearer token taşır (eski sahte "X-Test-Sub" şeması kaldırıldı).
[Collection(DatabaseCollection.Name)]
public class UserApiIntegrationTests(PostgresTemplateFixture fixture)
{
    private static WebApplicationFactory<Program> Factory(TestDatabase db) => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseSetting("JWT_SECRET", "dGVzdC1qd3Qtc2VjcmV0LXRlc3Qtand0LXNlY3JldC0xMjM0NTY3OA==");
        b.UseSetting("DB_URL", db.JdbcUrl);
        b.UseSetting("DB_USERNAME", db.Username);
        b.UseSetting("DB_PASSWORD", db.Password);
        b.UseSetting("FINSIGHT_SCHEMA_VALIDATE", "true");
    });

    // Token'ı uygulamanın DI'daki JwtService'i üretir: imza anahtarı, saat ve claim'ler üretimle aynı
    private static string Token(WebApplicationFactory<Program> factory, long userId)
        => factory.Services.GetRequiredService<IJwtService>().GenerateAccessToken(userId, true);

    private static HttpRequestMessage Request(WebApplicationFactory<Program> factory, HttpMethod method, long userId, string? json = null)
    {
        var request = new HttpRequestMessage(method, "/api/users/me");
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {Token(factory, userId)}");
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }
        return request;
    }

    [Fact]
    public async Task GetMe_returnsTheStoredProfileInJavaJsonShape()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var id = await db.ScalarAsync<long>(
            "INSERT INTO users (first_name, last_name, email, pending_email, phone, birthday, email_verified, created_at) "
            + "VALUES ('Mehmet', NULL, 'mehmet@example.com', 'yeni@example.com', '+905551234567', DATE '1995-04-20', TRUE, TIMESTAMPTZ '2026-12-05 21:03:38.120+00') RETURNING id");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Get, id));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be(
            $"{{\"id\":{id},\"firstName\":\"Mehmet\",\"lastName\":null,\"email\":\"mehmet@example.com\",\"pendingEmail\":\"yeni@example.com\","
            + "\"phone\":\"+905551234567\",\"birthday\":\"1995-04-20\",\"emailVerified\":true,\"createdAt\":\"2026-12-05T21:03:38.120Z\"}");
    }

    [Fact]
    public async Task GetMe_unknownUser_returns404()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Get, 424242));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().Contain("\"title\":\"Not Found\"").And.Contain("\"detail\":\"User not found\"");
    }

    [Fact]
    public async Task PatchMe_updatesOnlySentFieldsAndPersists()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var id = await UserTestSupport.InsertUserAsync(db, "ayse@example.com", "Ayşe", phone: "+905550000000");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Patch, id,
            "{\"firstName\":\"  Fatma \",\"birthday\":\"1995-04-20\",\"lastName\":\"Yılmaz\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("firstName").GetString().Should().Be("Fatma");
        json.RootElement.GetProperty("lastName").GetString().Should().Be("Yılmaz");
        json.RootElement.GetProperty("birthday").GetString().Should().Be("1995-04-20");
        json.RootElement.GetProperty("phone").GetString().Should().Be("+905550000000");   // gönderilmedi: dokunulmadı
        (await db.ScalarAsync<string>("SELECT first_name FROM users WHERE id = @id", ("id", id))).Should().Be("Fatma");
    }

    [Fact]
    public async Task PatchMe_nullClearsThePhone()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var id = await UserTestSupport.InsertUserAsync(db, "ayse@example.com", phone: "+905550000000");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Patch, id, "{\"phone\":null}"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await db.ScalarAsync<string>("SELECT phone FROM users WHERE id = @id", ("id", id))).Should().BeNull();
    }

    [Fact]
    public async Task PatchMe_phoneOfAnotherUser_returns409PhoneConflict()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await UserTestSupport.InsertUserAsync(db, "baska@example.com", phone: "+905551234567");
        var id = await UserTestSupport.InsertUserAsync(db, "ayse@example.com");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Patch, id, "{\"phone\":\"+905551234567\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Phone Conflict\",\"status\":409,\"detail\":\"Phone already exists\","
            + "\"instance\":\"/api/users/me\",\"code\":\"PHONE_ALREADY_EXISTS\"}");
    }

    [Fact]
    public async Task PatchMe_emailInBody_returns400AndChangesNothing()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var id = await UserTestSupport.InsertUserAsync(db, "ayse@example.com");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(factory, HttpMethod.Patch, id, "{\"email\":\"hacker@example.com\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("\"errors\":{\"email\":[\"Field is unknown or cannot be updated here\"]}");
        (await db.ScalarAsync<string>("SELECT email FROM users WHERE id = @id", ("id", id))).Should().Be("ayse@example.com");
    }

    // ---------- gerçek JWT hattı (Java 401 beklentileri) ----------

    [Fact]
    public async Task GetMe_withoutToken_returns401ProblemDetail_andTheDatabaseIsNotTouched()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await UserTestSupport.InsertUserAsync(db, "ayse@example.com");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().GetAsync("/api/users/me");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().Should().Be("Bearer");
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Unauthorized\",\"status\":401,"
            + "\"detail\":\"Authentication required: token is missing, invalid or expired\",\"instance\":\"/api/users/me\"}");
    }

    [Fact]
    public async Task PatchMe_withoutToken_returns401_andChangesNothing()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var id = await UserTestSupport.InsertUserAsync(db, "ayse@example.com", "Ayşe");
        await using var factory = Factory(db);
        var request = new HttpRequestMessage(HttpMethod.Patch, "/api/users/me")
        {
            Content = new StringContent("{\"firstName\":\"Fatma\"}", Encoding.UTF8, "application/json"),
        };

        var response = await factory.CreateClient().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await db.ScalarAsync<string>("SELECT first_name FROM users WHERE id = @id", ("id", id))).Should().Be("Ayşe");
    }

    [Fact]
    public async Task GetMe_withForgedToken_returns401()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var factory = Factory(db);
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/users/me");
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer eyJhbGciOiJub25lIn0.eyJzdWIiOiIxIn0.");

        var response = await factory.CreateClient().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task UnknownPath_isAuthenticatedBefore404_withoutToken401_withToken404()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var factory = Factory(db);
        var client = factory.CreateClient();

        (await client.GetAsync("/api/nope")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var withToken = new HttpRequestMessage(HttpMethod.Get, "/api/nope");
        withToken.Headers.TryAddWithoutValidation("Authorization", $"Bearer {Token(factory, 1)}");
        (await client.SendAsync(withToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Health_isOpen_withoutToken_andLockedForOtherMethods()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var factory = Factory(db);
        var client = factory.CreateClient();

        var health = await client.GetAsync("/api/health");
        health.StatusCode.Should().Be(HttpStatusCode.OK);
        (await health.Content.ReadAsStringAsync()).Should().Be("Finsight API is running");

        (await client.PostAsync("/api/health", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
