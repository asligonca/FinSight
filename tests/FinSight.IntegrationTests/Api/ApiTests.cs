using System.Net;
using FinSight.IntegrationTests.Support;
using FinSight.Modules.Auth.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.IntegrationTests.Api;

// Gerçek Program'ın (ayar okuma, DI, ara katman) ayağa kalkışı. DB'siz varyant: FINSIGHT_MIGRATE=false.
[Collection(DatabaseCollection.Name)]
public class ApiTests(PostgresTemplateFixture fixture)
{
    private const string JwtSecret = "dGVzdC1qd3Qtc2VjcmV0LXRlc3Qtand0LXNlY3JldC0xMjM0NTY3OA==";

    private static WebApplicationFactory<Program> DbLessFactory() => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseSetting("JWT_SECRET", JwtSecret);
        b.UseSetting("DB_PASSWORD", "unused");
        b.UseSetting("FINSIGHT_MIGRATE", "false");
    });

    [Fact]
    public async Task Health_get_returnsPlainTextBody()
    {
        await using var factory = DbLessFactory();

        var response = await factory.CreateClient().GetAsync("/api/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        // Spring: "text/plain;charset=UTF-8" (HttpClient başlığı yeniden biçimlendirdiği için ham değere bakılır)
        response.Content.Headers.NonValidated["Content-Type"].ToString().Should().Be("text/plain;charset=UTF-8");
        response.Headers.GetValues("X-Frame-Options").Should().Equal("DENY");
        response.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
        (await response.Content.ReadAsStringAsync()).Should().Be("Finsight API is running");
    }

    // Spring requestMatchers(HttpMethod.GET, "/api/health") HEAD'i eşlemez: Java'da token'sız HEAD 401 alır (parite korunur)
    [Fact]
    public async Task Health_head_withoutToken_returns401_likeSpringSecurity()
    {
        await using var factory = DbLessFactory();

        var response = await factory.CreateClient().SendAsync(new HttpRequestMessage(HttpMethod.Head, "/api/health"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Health_head_withToken_isAccepted()
    {
        await using var factory = DbLessFactory();

        var response = await factory.CreateClient().SendAsync(Authorized(factory, HttpMethod.Head, "/api/health"));

        // Gövdeyi atmak sunucunun (Kestrel) işidir; TestServer atmaz, bu yüzden yalnızca durum kodu doğrulanır
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Health_post_withoutToken_returns401_beforeTheMethodCheck()
    {
        await using var factory = DbLessFactory();

        var response = await factory.CreateClient().PostAsync("/api/health", new StringContent(""));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Health_post_withToken_returns405ProblemDetail()
    {
        await using var factory = DbLessFactory();
        var request = Authorized(factory, HttpMethod.Post, "/api/health");
        request.Content = new StringContent("");

        var response = await factory.CreateClient().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"Method 'POST' is not supported.\",\"status\":405,\"title\":\"Method Not Allowed\"}");
        response.Content.Headers.Allow.Should().Contain("GET");
    }

    [Fact]
    public async Task UnknownPath_withToken_returns404ProblemDetail()
    {
        await using var factory = DbLessFactory();

        var response = await factory.CreateClient().SendAsync(Authorized(factory, HttpMethod.Get, "/api/nope"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"No static resource api/nope.\",\"status\":404,\"title\":\"Not Found\"}");
    }

    [Fact]
    public async Task UnknownPath_withoutToken_returns401_notFound()
    {
        await using var factory = DbLessFactory();

        var response = await factory.CreateClient().GetAsync("/api/nope");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // Uygulamanın kendi JwtService'iyle imzalı geçerli token
    private static HttpRequestMessage Authorized(WebApplicationFactory<Program> factory, HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {factory.Services.GetRequiredService<IJwtService>().GenerateAccessToken(1, true)}");
        return request;
    }

    [Fact]
    public async Task Startup_emptyJwtSecret_stopsWithoutLeakingOtherSecrets()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("DB_PASSWORD", "super-secret-db-pw");
            b.UseSetting("FINSIGHT_MIGRATE", "false");
            b.UseSetting("JWT_SECRET", "");
        });

        var act = () => factory.CreateClient();

        var ex = act.Should().Throw<Exception>().Which;
        ex.ToString().Should().NotContain("super-secret-db-pw");
    }

    [Fact]
    public async Task Startup_weakJwtSecret_stopsTheApplication()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("JWT_SECRET", "YWJj");
            b.UseSetting("DB_PASSWORD", "x");
            b.UseSetting("FINSIGHT_MIGRATE", "false");
        });

        var act = () => factory.CreateClient();

        act.Should().Throw<Exception>().Which.ToString().Should().Contain("JWT_SECRET");
    }

    [Fact]
    public async Task Startup_withDatabase_migratesAndValidatesSchemaUsingJdbcStyleUrl()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("JWT_SECRET", JwtSecret);
            b.UseSetting("DB_URL", db.JdbcUrl);
            b.UseSetting("DB_USERNAME", db.Username);
            b.UseSetting("DB_PASSWORD", db.Password);
            b.UseSetting("FINSIGHT_SCHEMA_VALIDATE", "true");
        });

        var response = await factory.CreateClient().GetAsync("/api/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await db.ScalarAsync<long>("SELECT count(*) FROM flyway_schema_history WHERE success")).Should().Be(5);
        (await db.ScalarAsync<string>("SELECT to_regclass('refresh_tokens')::text")).Should().Be("refresh_tokens");
    }

    [Fact]
    public async Task Startup_springDatasourceUrl_takesPrecedenceOverDbUrl()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("JWT_SECRET", JwtSecret);
            b.UseSetting("DB_URL", "jdbc:postgresql://unreachable.invalid:1/none");
            b.UseSetting("SPRING_DATASOURCE_URL", db.JdbcUrl);
            b.UseSetting("DB_USERNAME", db.Username);
            b.UseSetting("DB_PASSWORD", db.Password);
        });

        (await factory.CreateClient().GetAsync("/api/health")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await db.ScalarAsync<long>("SELECT count(*) FROM flyway_schema_history")).Should().Be(5);
    }

    // Java FinSightApplicationTests.contextLoads (@SpringBootTest + ddl-auto=validate): gerçek Program, TÜM modüller, migrate + şema doğrulaması
    [Fact]
    public async Task ContextLoads_wholeApplicationStartsAgainstRealDatabaseWithSchemaValidation()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("JWT_SECRET", JwtSecret);
            b.UseSetting("DB_URL", db.JdbcUrl);
            b.UseSetting("DB_USERNAME", db.Username);
            b.UseSetting("DB_PASSWORD", db.Password);
            b.UseSetting("FINSIGHT_SCHEMA_VALIDATE", "true");
            b.UseSetting("ACCOUNT_PURGE_CRON", "-");
            b.UseSetting("REFRESH_TOKEN_CLEANUP_CRON", "-");
        });

        using var client = factory.CreateClient();

        (await client.GetAsync("/api/health")).StatusCode.Should().Be(HttpStatusCode.OK);
        // Zamanlanmış işler (varsayılan cron'larla) açılışta ayağa kalkar: iki arka plan servisi kayıtlı
        factory.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>()
            .Select(h => h.GetType().Name).Should().Contain(["AccountPurgeBackgroundService", "RefreshTokenCleanupBackgroundService"]);
    }

    // ddl-auto=validate'in olumsuz yönü: model ile şema ayrışırsa uygulama AÇILMAZ (Spring bağlamı başlatmaz)
    [Fact]
    public async Task ContextLoads_schemaDriftedFromModel_stopsTheApplication()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await db.ExecuteAsync("ALTER TABLE refresh_tokens DROP COLUMN used_at");
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("JWT_SECRET", JwtSecret);
            b.UseSetting("DB_URL", db.JdbcUrl);
            b.UseSetting("DB_USERNAME", db.Username);
            b.UseSetting("DB_PASSWORD", db.Password);
            b.UseSetting("FINSIGHT_SCHEMA_VALIDATE", "true");
            b.UseSetting("ACCOUNT_PURGE_CRON", "-");
            b.UseSetting("REFRESH_TOKEN_CLEANUP_CRON", "-");
        });

        var act = () => factory.CreateClient();

        act.Should().Throw<Exception>().Which.ToString().Should().Contain("used_at");
    }
}
