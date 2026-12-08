using FinSight.Modules.Auth.Security;
using FinSight.SharedKernel.Configuration;
using FinSight.UnitTests.Support;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FinSight.UnitTests.Auth;

// Java JwtServiceTest
public class JwtServiceTests
{
    private static readonly DateTimeOffset FixedNow = DateTimeOffset.Parse("2026-12-05T12:00:00Z");
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(15);

    // Sadece test anahtarı: "0123456789abcdef0123456789abcdef" (32 bayt) -> Base64
    private const string TestSecretBase64 = "MDEyMzQ1Njc4OWFiY2RlZjAxMjM0NTY3ODlhYmNkZWY=";

    private readonly JwtOptions _options = new() { Secret = TestSecretBase64, AccessTokenTtl = Ttl };
    private readonly JwtService _jwtService;

    public JwtServiceTests()
    {
        _jwtService = new JwtService(_options, TestClock.Create(FixedNow));
    }

    [Fact]
    public async Task GenerateAccessToken_validUserId_containsIssuerAndSubject()
    {
        var token = _jwtService.GenerateAccessToken(2L, true);

        var jwt = await DecodeAsync(token);
        jwt.Issuer.Should().Be("finsight");
        jwt.Subject.Should().Be("2");
    }

    [Fact]
    public async Task GenerateAccessToken_validUserId_expiresAfterTtl()
    {
        var token = _jwtService.GenerateAccessToken(2L, true);

        var jwt = await DecodeAsync(token);
        new DateTimeOffset(jwt.IssuedAt).Should().Be(DateTimeOffset.Parse("2026-12-05T12:00:00Z"));
        new DateTimeOffset(jwt.ValidTo).Should().Be(DateTimeOffset.Parse("2026-12-05T12:15:00Z"));
    }

    // Java'daki generateAccessToken_nullUserId_throwsNpe karşılığı yok: parametre `long` (null alamaz), Java'da `Long` idi.
    // "null" metnini sessizce sub'a yazma hatası türü derleme zamanında imkansız; sub her zaman sayı metni olur.
    [Fact]
    public async Task GenerateAccessToken_subjectIsAlwaysTheNumericIdAsText()
    {
        var jwt = await DecodeAsync(_jwtService.GenerateAccessToken(long.MaxValue, false));

        jwt.Subject.Should().Be("9223372036854775807");
        jwt.TryGetPayloadValue<string>("sub", out var raw).Should().BeTrue();   // JSON sayı değil, metin
        raw.Should().Be("9223372036854775807");
    }

    [Fact]
    public async Task GenerateAccessToken_emailVerifiedFlag_isWrittenAsClaim()
    {
        var verified = await DecodeAsync(_jwtService.GenerateAccessToken(2L, true));
        var unverified = await DecodeAsync(_jwtService.GenerateAccessToken(2L, false));

        verified.GetPayloadValue<bool>("email_verified").Should().BeTrue();
        unverified.GetPayloadValue<bool>("email_verified").Should().BeFalse();
    }

    // Java'da yok: OPUS-ARCH §4 claim kümesi ve sırası, başlık HS256
    [Fact]
    public async Task GenerateAccessToken_hasExactlyTheDocumentedClaimsInOrder_andHs256Header()
    {
        var token = _jwtService.GenerateAccessToken(2L, true);

        var jwt = await DecodeAsync(token);
        jwt.Alg.Should().Be("HS256");
        var payload = System.Text.Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(token.Split('.')[1]));
        payload.Should().Be($"{{\"iss\":\"finsight\",\"sub\":\"2\",\"iat\":{FixedNow.ToUnixTimeSeconds()},\"exp\":{FixedNow.AddMinutes(15).ToUnixTimeSeconds()},\"email_verified\":true}}");
    }

    [Fact]
    public void AccessTokenTtlSeconds_isTheConfiguredTtlInSeconds()
    {
        _jwtService.AccessTokenTtlSeconds.Should().Be(900);
    }

    [Fact]
    public async Task GenerateAccessToken_isRejectedWithAnotherSecret()
    {
        var token = _jwtService.GenerateAccessToken(2L, true);
        var otherKey = new SymmetricSecurityKey("another-secret-another-secret-123456"u8.ToArray());

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, Parameters(otherKey));

        result.IsValid.Should().BeFalse();
    }

    // Aynı anahtarla çöz; zaman kontrolü de donmuş saate göre yapılsın
    private async Task<JsonWebToken> DecodeAsync(string token)
    {
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, Parameters(new SymmetricSecurityKey(_options.GetSecretBytes())));
        result.IsValid.Should().BeTrue(result.Exception?.Message);
        return (JsonWebToken)result.SecurityToken;
    }

    private static TokenValidationParameters Parameters(SecurityKey key) => new()
    {
        IssuerSigningKey = key,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ValidateIssuer = false,
        ValidateAudience = false,
        ClockSkew = TimeSpan.Zero,
        LifetimeValidator = JwtLifetimeValidator.Create(TestClock.Create(FixedNow), TimeSpan.Zero),
    };
}
