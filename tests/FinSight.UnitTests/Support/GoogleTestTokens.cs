using System.Security.Cryptography;
using System.Text.Json;
using FinSight.Modules.Auth.Security;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FinSight.UnitTests.Support;

// Gerçek RSA anahtarıyla imzalanmış Google ID token'ları: Google'ın JWKS'i yerine test anahtarı kullanılır, KURALLAR aynı
public static class GoogleTestTokens
{
    public const string ClientId = "finsight-test.apps.googleusercontent.com";
    public const string KeyId = "google-key";

    // Java JwtClaimsSet.builder() ile aynı alanlar; sıra korunur
    public static Dictionary<string, object?> ValidClaims(DateTimeOffset now) => new()
    {
        ["iss"] = "https://accounts.google.com",
        ["aud"] = new[] { ClientId },
        ["sub"] = "google-sub-123",
        ["iat"] = now.ToUnixTimeSeconds(),
        ["exp"] = now.AddMinutes(30).ToUnixTimeSeconds(),
        ["email"] = "ayse@example.com",
        ["email_verified"] = true,
        ["given_name"] = "Ayşe",
        ["family_name"] = "Yılmaz",
    };

    // email olmayan en küçük token
    public static Dictionary<string, object?> MinimalClaims(DateTimeOffset now) => new()
    {
        ["iss"] = "https://accounts.google.com",
        ["aud"] = new[] { ClientId },
        ["sub"] = "s",
        ["iat"] = now.ToUnixTimeSeconds(),
        ["exp"] = now.AddSeconds(600).ToUnixTimeSeconds(),
    };

    public static RsaSecurityKey NewKey(string keyId = KeyId) => new(RSA.Create(2048)) { KeyId = keyId };

    public static RsaSecurityKey PublicOnly(RsaSecurityKey key)
    {
        var parameters = key.Rsa.ExportParameters(false);
        return new RsaSecurityKey(parameters) { KeyId = key.KeyId };
    }

    public static string Sign(IDictionary<string, object?> claims, RsaSecurityKey key, string algorithm = SecurityAlgorithms.RsaSha256)
        => new JsonWebTokenHandler().CreateToken(JsonSerializer.Serialize(claims), new SigningCredentials(key, algorithm));

    // Aynı kid'li başlık, HMAC imzası: algoritma karışıklığı saldırısı
    public static string SignWithHmac(IDictionary<string, object?> claims, string algorithm = SecurityAlgorithms.HmacSha256)
    {
        var secret = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(64)) { KeyId = KeyId };
        return new JsonWebTokenHandler().CreateToken(JsonSerializer.Serialize(claims), new SigningCredentials(secret, algorithm));
    }

    // alg=none: imzasız token
    public static string Unsigned(IDictionary<string, object?> claims)
    {
        var header = Base64UrlEncoder.Encode($"{{\"alg\":\"none\",\"kid\":\"{KeyId}\"}}");
        return $"{header}.{Base64UrlEncoder.Encode(JsonSerializer.Serialize(claims))}.";
    }
}

// Test için bellek anahtar kaynağı (üretimde HttpGoogleSigningKeySource)
public sealed class InMemoryGoogleKeySource(params SecurityKey[] keys) : IGoogleSigningKeySource
{
    public List<string?> RequestedKeyIds { get; } = [];

    public Exception? Failure { get; set; }

    public Task<IReadOnlyList<SecurityKey>> GetSigningKeysAsync(string? keyId, CancellationToken cancellationToken)
    {
        RequestedKeyIds.Add(keyId);
        if (Failure is not null)
        {
            throw Failure;
        }
        return Task.FromResult<IReadOnlyList<SecurityKey>>([.. keys.Where(k => keyId is null || k.KeyId == keyId)]);
    }
}
