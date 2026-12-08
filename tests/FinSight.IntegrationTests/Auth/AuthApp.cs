using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FinSight.IntegrationTests.Support;
using FinSight.Modules.Auth.Mail;
using FinSight.Modules.Auth.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using MimeKit;

namespace FinSight.IntegrationTests.Auth;

// Gerçek Program + gerçek PostgreSQL + gerçek servisler + GERÇEK JWT hattı. Yalnız dış dünya sahte:
//  - IMailSender: gönderilen mailler yakalanır (doğrulama token'ı linkten okunur)
//  - IGoogleSigningKeySource: Google'ın JWKS'i yerine bellek RSA anahtarı (GERÇEK GoogleIdTokenVerifier kuralları çalışır)
//  - TimeProvider: FakeTimeProvider (süre dolumu, bekleme süresi, refresh TTL zamanı ilerleterek sınanır)
internal sealed class AuthApp : IAsyncDisposable
{
    public const string Password = "cok-uzun-bir-sifre-123";
    public const string NewPassword = "yeni-cok-uzun-sifre-456";
    public const string GoogleClientId = "finsight-test.apps.googleusercontent.com";

    private readonly WebApplicationFactory<Program> _factory;
    private int _counter;

    private AuthApp(TestDatabase db, bool googleConfigured)
    {
        Db = db;
        // Gerçek saatten başlar: Postgres now() ile aynı dünyada kalsın
        Clock = new FakeTimeProvider(DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
        GoogleKey = new RsaSecurityKey(RSA.Create(2048)) { KeyId = "google-key" };
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("JWT_SECRET", "dGVzdC1qd3Qtc2VjcmV0LXRlc3Qtand0LXNlY3JldC0xMjM0NTY3OA==");
            b.UseSetting("DB_URL", db.JdbcUrl);
            b.UseSetting("DB_USERNAME", db.Username);
            b.UseSetting("DB_PASSWORD", db.Password);
            b.UseSetting("FINSIGHT_SCHEMA_VALIDATE", "true");
            b.UseSetting("ACCOUNT_PURGE_CRON", "-");
            b.UseSetting("REFRESH_TOKEN_CLEANUP_CRON", "-");
            if (googleConfigured)
            {
                b.UseSetting("GOOGLE_CLIENT_ID", GoogleClientId);
            }
            b.ConfigureServices(services =>
            {
                services.AddSingleton<TimeProvider>(Clock);
                services.AddSingleton<IMailSender>(Mails);
                services.AddSingleton<IGoogleSigningKeySource>(new FixedGoogleKeySource(GoogleKey));
            });
        });
        // Secure cookie http üzerinden kabın içinde geri gönderilmez: cookie'yi biz taşıyoruz, başlık harfi harfine okunur
        Client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false });
    }

    public TestDatabase Db { get; }

    public FakeTimeProvider Clock { get; }

    public HttpClient Client { get; }

    public CapturingMailSender Mails { get; } = new();

    public RsaSecurityKey GoogleKey { get; }

    public static AuthApp Create(TestDatabase db, bool googleConfigured = true) => new(db, googleConfigured);

    public string NextEmail(string prefix = "user") => $"{prefix}{Interlocked.Increment(ref _counter)}@example.com";

    // ---------- HTTP ----------

    public Task<HttpResponseMessage> PostAsync(
        string path, object? body = null, string? bearer = null, string? cookie = null, string? requestedWith = null, string? rawJson = null)
        => Client.SendAsync(BuildRequest(HttpMethod.Post, path, body, bearer, cookie, requestedWith, rawJson));

    public Task<HttpResponseMessage> GetAsync(string path, string? bearer = null)
        => Client.SendAsync(BuildRequest(HttpMethod.Get, path, null, bearer, null, null, null));

    public Task<HttpResponseMessage> PatchAsync(string path, string json, string bearer)
        => Client.SendAsync(BuildRequest(HttpMethod.Patch, path, null, bearer, null, null, json));

    // Refresh/logout: CSRF başlığı + cookie
    public Task<HttpResponseMessage> RefreshAsync(string? refreshToken)
        => PostAsync("/api/auth/refresh", cookie: refreshToken is null ? null : $"refresh_token={refreshToken}", requestedWith: "FinSight");

    public Task<HttpResponseMessage> LogoutAsync(string? refreshToken)
        => PostAsync("/api/auth/logout", cookie: refreshToken is null ? null : $"refresh_token={refreshToken}", requestedWith: "FinSight");

    public Task<HttpResponseMessage> VerifyPostAsync(string token)
        => Client.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/api/auth/verify-email")
        {
            Content = new StringContent("token=" + Uri.EscapeDataString(token), Encoding.UTF8, "application/x-www-form-urlencoded"),
        });

    private static HttpRequestMessage BuildRequest(
        HttpMethod method, string path, object? body, string? bearer, string? cookie, string? requestedWith, string? rawJson)
    {
        var request = new HttpRequestMessage(method, path);
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }
        if (cookie is not null)
        {
            request.Headers.TryAddWithoutValidation("Cookie", cookie);
        }
        if (requestedWith is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Requested-With", requestedWith);
        }
        var json = rawJson ?? (body is null ? null : JsonSerializer.Serialize(body));
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }
        return request;
    }

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    // ---------- akışlar ----------

    public async Task<(long Id, string Email)> RegisterAsync(string? email = null, string password = Password, string firstName = "Ali")
    {
        email ??= NextEmail();
        var response = await PostAsync("/api/auth/register", new { firstName, lastName = "Veli", email, password });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var json = await JsonAsync(response);
        // Gövde id taşımaz (e-posta sızıntısı kapalı): id testte doğrudan veritabanından okunur
        var address = json.GetProperty("email").GetString()!;
        var id = await Db.ScalarAsync<long>("SELECT id FROM users WHERE email = @e", ("e", address));
        return (id, address);
    }

    // Kayıt + mailden token + POST doğrulama
    public async Task<(long Id, string Email)> RegisterVerifiedAsync(string? email = null, string password = Password)
    {
        var (id, address) = await RegisterAsync(email, password);
        var verify = await VerifyPostAsync(Mails.LastTokenFor(address));
        verify.StatusCode.Should().Be(HttpStatusCode.OK);
        return (id, address);
    }

    public async Task<LoginResult> LoginAsync(string email, string password = Password)
    {
        var response = await PostAsync("/api/auth/login", new { email, password });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await LoginResult.FromAsync(response);
    }

    public async Task<LoginResult> GoogleLoginAsync(string idToken)
    {
        var response = await PostAsync("/api/auth/google", new { idToken });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await LoginResult.FromAsync(response);
    }

    public async Task<JsonElement> MeAsync(string access)
    {
        var response = await GetAsync("/api/users/me", access);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await JsonAsync(response);
    }

    // ---------- Google ----------

    public string GoogleToken(string sub, string email, bool emailVerified = true, string audience = GoogleClientId,
        string givenName = "Ayşe", string familyName = "Yılmaz", RsaSecurityKey? key = null)
    {
        var now = Clock.GetUtcNow();
        var claims = new Dictionary<string, object?>
        {
            ["iss"] = "https://accounts.google.com",
            ["aud"] = new[] { audience },
            ["sub"] = sub,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = now.AddMinutes(30).ToUnixTimeSeconds(),
            ["email"] = email,
            ["email_verified"] = emailVerified,
            ["given_name"] = givenName,
            ["family_name"] = familyName,
        };
        return new JsonWebTokenHandler().CreateToken(JsonSerializer.Serialize(claims),
            new SigningCredentials(key ?? GoogleKey, SecurityAlgorithms.RsaSha256));
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _factory.DisposeAsync();
        GoogleKey.Rsa.Dispose();
    }
}

// Giriş/yenileme yanıtı: access token + ham Set-Cookie başlığı + cookie'deki ham refresh token
internal sealed record LoginResult(string AccessToken, long ExpiresIn, string SetCookie, string RefreshToken)
{
    public static async Task<LoginResult> FromAsync(HttpResponseMessage response)
    {
        var json = await AuthApp.JsonAsync(response);
        var setCookie = response.Headers.GetValues("Set-Cookie").Should().ContainSingle().Which;
        var raw = Regex.Match(setCookie, "^refresh_token=([^;]+);").Groups[1].Value;
        return new LoginResult(json.GetProperty("accessToken").GetString()!, json.GetProperty("expiresIn").GetInt64(), setCookie, raw);
    }
}

// Gönderilen mailleri toplar (Java: mock JavaMailSender + ArgumentCaptor)
internal sealed class CapturingMailSender : IMailSender
{
    private readonly List<MimeMessage> _sent = [];

    public IReadOnlyList<MimeMessage> Sent
    {
        get
        {
            lock (_sent)
            {
                return [.. _sent];
            }
        }
    }

    public Task SendAsync(MimeMessage message, CancellationToken cancellationToken = default)
    {
        lock (_sent)
        {
            _sent.Add(message);
        }
        return Task.CompletedTask;
    }

    public IReadOnlyList<MimeMessage> To(string address)
        => [.. Sent.Where(m => m.To.Mailboxes.Any(a => string.Equals(a.Address, address, StringComparison.OrdinalIgnoreCase)))];

    // Mailin gövdesindeki doğrulama linkinden HAM token (DB'de yalnız hash'i var)
    public string LastTokenFor(string address)
    {
        var message = To(address).LastOrDefault(m => m.HtmlBody?.Contains("verify-email?token=") == true)
                      ?? throw new InvalidOperationException($"{address} adresine doğrulama maili gitmedi");
        return Regex.Match(message.HtmlBody!, @"verify-email\?token=([^""&\s<]+)").Groups[1].Value;
    }
}

internal sealed class FixedGoogleKeySource(params SecurityKey[] keys) : IGoogleSigningKeySource
{
    public Task<IReadOnlyList<SecurityKey>> GetSigningKeysAsync(string? keyId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<SecurityKey>>([.. keys.Where(k => keyId is null || k.KeyId == keyId)]);
}
