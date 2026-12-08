using System.Globalization;
using System.Text;
using System.Text.Json;
using FinSight.SharedKernel.Configuration;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FinSight.Modules.Auth.Security;

public sealed class JwtService : IJwtService
{
    public const string Issuer = "finsight";

    private readonly JsonWebTokenHandler _handler = new();
    private readonly SigningCredentials _credentials;
    private readonly TimeProvider _clock;
    private readonly TimeSpan _accessTokenTtl;

    // Anahtar JwtOptions'tan (JWT_SECRET Base64, en az 32 bayt: zayıf sır açılışı durdurur). Doğrulama tarafı (Api) aynı baytları kullanır.
    public JwtService(JwtOptions options, TimeProvider clock)
    {
        _credentials = new SigningCredentials(new SymmetricSecurityKey(options.GetSecretBytes()), SecurityAlgorithms.HmacSha256);
        _clock = clock;
        _accessTokenTtl = options.AccessTokenTtl;
    }

    public string GenerateAccessToken(long userId, bool emailVerified)
    {
        var now = _clock.GetUtcNow();

        // Yük elle yazılır: claim SIRASI sabit (iss, sub, iat, exp, email_verified) ve sub Java gibi METİN ("2"), sayı değil.
        // iat/exp NumericDate (saniye). Anahtar adlarının hiçbiri kullanıcı girdisi değil, kaçış sorunu yok.
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("iss", Issuer);
            writer.WriteString("sub", userId.ToString(CultureInfo.InvariantCulture));
            writer.WriteNumber("iat", now.ToUnixTimeSeconds());
            writer.WriteNumber("exp", (now + _accessTokenTtl).ToUnixTimeSeconds());
            writer.WriteBoolean("email_verified", emailVerified);
            writer.WriteEndObject();
        }

        return _handler.CreateToken(Encoding.UTF8.GetString(stream.ToArray()), _credentials);
    }

    // Java Duration.toSeconds(): aşağı yuvarlar
    public long AccessTokenTtlSeconds => (long)Math.Floor(_accessTokenTtl.TotalSeconds);
}
