using System.Security.Cryptography;
using System.Text.Json;
using FinSight.Api.Errors;
using FinSight.Api.Security;
using FinSight.Modules.Auth;
using FinSight.Modules.Auth.Security;
using FinSight.SharedKernel;
using FinSight.SharedKernel.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FinSight.UnitTests.Support;

// Gerçek JWT hattı (JwtBearer + FallbackPolicy + geçersiz-Bearer ara katmanı) DB'siz TestServer'da.
// Eski sahte "X-Test-Sub" şeması yerine web testleri artık gerçek imzalı token ile kimlik doğrular.
public static class JwtTestSupport
{
    public static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-07T12:00:00Z");

    public static FinSightSettings Settings() => FinSightSettings.Load(TestSettings.Reader(TestSettings.Minimal()));

    // Üretimdeki kayıtların aynısı: ayarlar + Auth güvenlik servisleri + Api kimlik doğrulama + ICurrentUser + genel hata eşlemeleri
    public static void AddRealAuthentication(this IServiceCollection services)
    {
        services.AddFinSightSettings(Settings());
        services.AddAuthSecurityServices();
        services.AddFrameworkErrorMappings();
        services.AddCurrentUser();
        services.AddFinSightAuthentication();
    }

    public static Task<TestApp> StartAsync(
        Action<IServiceCollection>? configureServices = null,
        Action<WebApplication>? configureApp = null,
        FakeTimeProvider? clock = null)
        => TestApp.StartAsync(
            services =>
            {
                services.AddRealAuthentication();
                configureServices?.Invoke(services);
            },
            app =>
            {
                app.UseFinSightAuthentication();
                configureApp?.Invoke(app);
            },
            clock ?? TestClock.Create(Now));

    // JwtService ile üretilmiş geçerli access token
    public static string AccessToken(this TestApp app, long userId, bool emailVerified = true)
        => app.Services.GetRequiredService<IJwtService>().GenerateAccessToken(userId, emailVerified);

    public static HttpRequestMessage WithBearer(this HttpRequestMessage request, string token)
    {
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
        return request;
    }

    public static HttpRequestMessage Request(HttpMethod method, string path, string? bearer = null)
    {
        var request = new HttpRequestMessage(method, path);
        return bearer is null ? request : request.WithBearer(bearer);
    }

    // ---- sahte / bozuk token üreticileri (hepsi AYNI 401 cevabını almalı) ----

    private static SymmetricSecurityKey RealKey() => new(Settings().Jwt.GetSecretBytes());

    private static string Payload(DateTimeOffset now, long expiresInSeconds = 300, bool withExp = true)
    {
        var claims = new Dictionary<string, object?>
        {
            ["iss"] = "finsight",
            ["sub"] = "2",
            ["iat"] = now.ToUnixTimeSeconds(),
            ["email_verified"] = true,
        };
        if (withExp)
        {
            claims["exp"] = now.ToUnixTimeSeconds() + expiresInSeconds;
        }
        return JsonSerializer.Serialize(claims);
    }

    // Doğru anahtar baytlarıyla ama başka algoritmayla (HS384/HS512): yalnız HS256 kabul. Kitaplık 40 baytlık anahtarla HS512 imzalamayı
    // reddettiği için imza elle (HMAC) hesaplanır: saldırgan sırrı biliyor olsa bile algoritmayı seçemez
    public static string SignedWith(string algorithm, DateTimeOffset? now = null)
    {
        var header = Base64UrlEncoder.Encode($"{{\"alg\":\"{algorithm}\",\"typ\":\"JWT\"}}");
        var signingInput = $"{header}.{Base64UrlEncoder.Encode(Payload(now ?? Now))}";
        var key = Settings().Jwt.GetSecretBytes();
        var data = System.Text.Encoding.ASCII.GetBytes(signingInput);
        byte[] signature = algorithm switch
        {
            SecurityAlgorithms.HmacSha384 => HMACSHA384.HashData(key, data),
            SecurityAlgorithms.HmacSha512 => HMACSHA512.HashData(key, data),
            _ => HMACSHA256.HashData(key, data),
        };
        return $"{signingInput}.{Base64UrlEncoder.Encode(signature)}";
    }

    // Başka bir sırla HS256
    public static string WrongSecret()
        => new JsonWebTokenHandler().CreateToken(Payload(Now),
            new SigningCredentials(new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)), SecurityAlgorithms.HmacSha256));

    // RS256 (asimetrik) imza
    public static string Rsa()
        => new JsonWebTokenHandler().CreateToken(Payload(Now),
            new SigningCredentials(new RsaSecurityKey(RSA.Create(2048)), SecurityAlgorithms.RsaSha256));

    // alg=none, imza yok
    public static string Unsigned()
        => $"{Base64UrlEncoder.Encode("{\"alg\":\"none\",\"typ\":\"JWT\"}")}.{Base64UrlEncoder.Encode(Payload(Now))}.";

    // Doğru imza ama exp yok
    public static string WithoutExpiration()
        => new JsonWebTokenHandler().CreateToken(Payload(Now, withExp: false), new SigningCredentials(RealKey(), SecurityAlgorithms.HmacSha256));

    // Geçerli token'ın yükü değiştirilmiş (sub=1), imza eski kalmış
    public static string Tampered(string validToken)
    {
        var parts = validToken.Split('.');
        var payload = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(Base64UrlEncoder.Decode(parts[1]))!;
        payload["sub"] = JsonSerializer.SerializeToElement("1");
        return $"{parts[0]}.{Base64UrlEncoder.Encode(JsonSerializer.Serialize(payload))}.{parts[2]}";
    }
}
