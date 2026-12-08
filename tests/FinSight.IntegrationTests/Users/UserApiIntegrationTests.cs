using System.Net;
using System.Text;
using System.Text.Json;
using FinSight.IntegrationTests.Support;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.IntegrationTests.Users;

// Gerçek Program + gerçek PostgreSQL + gerçek UserService + controller. Yalnız kimlik doğrulama sahte (TestAuthHandler);
// gerçek JWT ve Java'nın 401/403 beklentileri adım 4/7'de gelir.
[Collection(DatabaseCollection.Name)]
public class UserApiIntegrationTests(PostgresTemplateFixture fixture)
{
    private sealed class UseAuthenticationFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.UseAuthentication();
            next(app);
        };
    }

    private static WebApplicationFactory<Program> Factory(TestDatabase db) => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseSetting("JWT_SECRET", "dGVzdC1qd3Qtc2VjcmV0LXRlc3Qtand0LXNlY3JldC0xMjM0NTY3OA==");
        b.UseSetting("DB_URL", db.JdbcUrl);
        b.UseSetting("DB_USERNAME", db.Username);
        b.UseSetting("DB_PASSWORD", db.Password);
        b.UseSetting("FINSIGHT_SCHEMA_VALIDATE", "true");
        b.ConfigureTestServices(services =>
        {
            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);
            services.AddSingleton<IStartupFilter, UseAuthenticationFilter>();
        });
    });

    private static HttpRequestMessage Request(HttpMethod method, long userId, string? json = null)
    {
        var request = new HttpRequestMessage(method, "/api/users/me");
        request.Headers.Add(TestAuthHandler.SubjectHeader, userId.ToString());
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

        var response = await factory.CreateClient().SendAsync(Request(HttpMethod.Get, id));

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

        var response = await factory.CreateClient().SendAsync(Request(HttpMethod.Get, 424242));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().Contain("\"title\":\"Not Found\"").And.Contain("\"detail\":\"User not found\"");
    }

    [Fact]
    public async Task PatchMe_updatesOnlySentFieldsAndPersists()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var id = await UserTestSupport.InsertUserAsync(db, "ayse@example.com", "Ayşe", phone: "+905550000000");
        await using var factory = Factory(db);

        var response = await factory.CreateClient().SendAsync(Request(HttpMethod.Patch, id,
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

        var response = await factory.CreateClient().SendAsync(Request(HttpMethod.Patch, id, "{\"phone\":null}"));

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

        var response = await factory.CreateClient().SendAsync(Request(HttpMethod.Patch, id, "{\"phone\":\"+905551234567\"}"));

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

        var response = await factory.CreateClient().SendAsync(Request(HttpMethod.Patch, id, "{\"email\":\"hacker@example.com\"}"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("\"errors\":{\"email\":[\"Field is unknown or cannot be updated here\"]}");
        (await db.ScalarAsync<string>("SELECT email FROM users WHERE id = @id", ("id", id))).Should().Be("ayse@example.com");
    }
}
