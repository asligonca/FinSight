using FinSight.Modules.Auth.Exceptions;
using FinSight.Modules.Auth.Security;
using FinSight.UnitTests.Support;
using Microsoft.IdentityModel.Tokens;
using static FinSight.UnitTests.Support.GoogleTestTokens;

namespace FinSight.UnitTests.Auth;

// Java GoogleIdTokenVerifierTest: gerçek RSA anahtarıyla imzalanmış token'lar, Google'ın JWKS'i yerine bellek anahtarı, KURALLAR aynı
public class GoogleIdTokenVerifierTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-07T12:00:00Z");

    private static readonly RsaSecurityKey GoogleKey = NewKey();
    private static readonly RsaSecurityKey AttackerKey = NewKey();   // aynı kid, FARKLI anahtar

    private readonly InMemoryGoogleKeySource _keys = new(PublicOnly(GoogleKey));
    private readonly GoogleIdTokenVerifier _verifier;

    public GoogleIdTokenVerifierTests()
    {
        _verifier = new GoogleIdTokenVerifier(ClientId, _keys, TestClock.Create(Now));
    }

    private static string Valid() => Sign(ValidClaims(Now), GoogleKey);

    private static Dictionary<string, object?> With(Dictionary<string, object?> claims, string name, object? value)
    {
        claims[name] = value;
        return claims;
    }

    [Fact]
    public async Task Verify_validToken_returnsProfile()
    {
        var profile = await _verifier.VerifyAsync(Valid());

        profile.Should().Be(new GoogleProfile("google-sub-123", "ayse@example.com", true, "Ayşe", "Yılmaz"));
    }

    [Fact]
    public async Task Verify_issuerWithoutScheme_isAlsoAccepted()
    {
        // Google iki biçimi de kullanır
        var token = Sign(With(ValidClaims(Now), "iss", "accounts.google.com"), GoogleKey);

        (await _verifier.VerifyAsync(token)).Sub.Should().Be("google-sub-123");
    }

    [Fact]
    public async Task Verify_emailVerifiedAsStringTrue_isTrue_andFalseOrMissingIsFalse()
    {
        (await _verifier.VerifyAsync(Sign(With(ValidClaims(Now), "email_verified", "true"), GoogleKey))).EmailVerified.Should().BeTrue();
        (await _verifier.VerifyAsync(Sign(With(ValidClaims(Now), "email_verified", false), GoogleKey))).EmailVerified.Should().BeFalse();
        (await _verifier.VerifyAsync(Sign(With(MinimalClaims(Now), "email", "a@example.com"), GoogleKey))).EmailVerified.Should().BeFalse();
    }

    [Fact]
    public async Task Verify_expiredToken_isRejected()
    {
        var claims = ValidClaims(Now);
        claims["iat"] = Now.AddHours(-2).ToUnixTimeSeconds();
        claims["exp"] = Now.AddHours(-1).ToUnixTimeSeconds();

        var act = () => _verifier.VerifyAsync(Sign(claims, GoogleKey));

        await act.Should().ThrowAsync<GoogleTokenInvalidException>();
    }

    [Fact]
    public async Task Verify_tokenForAnotherApplication_isRejected()
    {
        // Başka bir uygulama için üretilmiş, imzası geçerli bir Google token'ı bizde işe yaramamalı
        var token = Sign(With(ValidClaims(Now), "aud", new[] { "baska-uygulama.apps.googleusercontent.com" }), GoogleKey);

        var act = () => _verifier.VerifyAsync(token);

        await act.Should().ThrowAsync<GoogleTokenInvalidException>();
    }

    [Fact]
    public async Task Verify_wrongIssuer_isRejected()
    {
        var token = Sign(With(ValidClaims(Now), "iss", "https://evil.example.com"), GoogleKey);

        var act = () => _verifier.VerifyAsync(token);

        await act.Should().ThrowAsync<GoogleTokenInvalidException>();
    }

    [Fact]
    public async Task Verify_signedWithDifferentKey_isRejected()
    {
        var forged = Sign(ValidClaims(Now), AttackerKey);

        var act = () => _verifier.VerifyAsync(forged);

        await act.Should().ThrowAsync<GoogleTokenInvalidException>();
    }

    [Fact]
    public async Task Verify_garbage_isRejected()
    {
        var act = () => _verifier.VerifyAsync("bu-bir-token-degil");

        await act.Should().ThrowAsync<GoogleTokenInvalidException>();
    }

    [Fact]
    public async Task Verify_missingEmail_isRejected()
    {
        var token = Sign(MinimalClaims(Now), GoogleKey);

        var act = () => _verifier.VerifyAsync(token);

        await act.Should().ThrowAsync<GoogleTokenInvalidException>();
    }

    [Fact]
    public async Task Verify_firstNameFallsBackToNameThenEmailPrefix_andLongNamesAreTruncated()
    {
        var withName = Sign(With(With(MinimalClaims(Now), "email", "mehmet.kaya@example.com"), "name", "Mehmet Kaya"), GoogleKey);
        var onlyEmail = Sign(With(MinimalClaims(Now), "email", "mehmet.kaya@example.com"), GoogleKey);
        var longGiven = Sign(With(With(MinimalClaims(Now), "email", "mehmet.kaya@example.com"), "given_name", new string('a', 150)), GoogleKey);

        (await _verifier.VerifyAsync(withName)).FirstName.Should().Be("Mehmet Kaya");
        (await _verifier.VerifyAsync(onlyEmail)).FirstName.Should().Be("mehmet.kaya");
        (await _verifier.VerifyAsync(longGiven)).FirstName.Should().HaveLength(100);
    }

    [Fact]
    public async Task Verify_notConfigured_throwsUnavailable()
    {
        var disabled = new GoogleIdTokenVerifier("", null, TestClock.Create(Now));

        disabled.IsConfigured.Should().BeFalse();
        var act = () => disabled.VerifyAsync(Valid());
        await act.Should().ThrowAsync<GoogleSignInUnavailableException>();
    }

    // ---- Java'da olmayan, kuralları sıkılaştıran ek senaryolar ----

    [Fact]
    public void IsConfigured_requiresNonBlankClientIdAndKeySource()
    {
        new GoogleIdTokenVerifier(ClientId, _keys, TestClock.Create(Now)).IsConfigured.Should().BeTrue();
        new GoogleIdTokenVerifier("   ", _keys, TestClock.Create(Now)).IsConfigured.Should().BeFalse();   // Java isBlank
        new GoogleIdTokenVerifier(null, _keys, TestClock.Create(Now)).IsConfigured.Should().BeFalse();
        new GoogleIdTokenVerifier(ClientId, null, TestClock.Create(Now)).IsConfigured.Should().BeFalse();
    }

    [Fact]
    public async Task Verify_unsignedAlgNoneToken_isRejected()
    {
        var act = () => _verifier.VerifyAsync(Unsigned(ValidClaims(Now)));

        await act.Should().ThrowAsync<GoogleTokenInvalidException>();
    }

    [Theory]
    [InlineData(SecurityAlgorithms.HmacSha256)]
    [InlineData(SecurityAlgorithms.HmacSha512)]
    public async Task Verify_hmacSignedToken_isRejected_algorithmConfusion(string algorithm)
    {
        var act = () => _verifier.VerifyAsync(SignWithHmac(ValidClaims(Now), algorithm));

        await act.Should().ThrowAsync<GoogleTokenInvalidException>();
    }

    [Fact]
    public async Task Verify_rs384Token_isRejected_onlyRs256IsAccepted()
    {
        var token = Sign(ValidClaims(Now), GoogleKey, SecurityAlgorithms.RsaSha384);

        var act = () => _verifier.VerifyAsync(token);

        await act.Should().ThrowAsync<GoogleTokenInvalidException>();
    }

    [Fact]
    public async Task Verify_audienceAsPlainStringOrListWithSeveralValues_isAcceptedWhenItContainsOurClientId()
    {
        (await _verifier.VerifyAsync(Sign(With(ValidClaims(Now), "aud", ClientId), GoogleKey))).Sub.Should().Be("google-sub-123");
        (await _verifier.VerifyAsync(Sign(With(ValidClaims(Now), "aud", new[] { "x", ClientId }), GoogleKey))).Sub.Should().Be("google-sub-123");
    }

    [Fact]
    public async Task Verify_missingAudience_isRejected()
    {
        var claims = ValidClaims(Now);
        claims.Remove("aud");

        var act = () => _verifier.VerifyAsync(Sign(claims, GoogleKey));

        await act.Should().ThrowAsync<GoogleTokenInvalidException>();
    }

    [Fact]
    public async Task Verify_clockSkewOf60Seconds_isTolerated_butNotMore()
    {
        // Java JwtTimestampValidator(60 sn): exp'ten 30 sn sonra hâlâ geçerli, 90 sn sonra değil
        var justExpired = With(ValidClaims(Now), "exp", Now.AddSeconds(-30).ToUnixTimeSeconds());
        var longExpired = With(ValidClaims(Now), "exp", Now.AddSeconds(-90).ToUnixTimeSeconds());
        var notYetValidWithinSkew = With(ValidClaims(Now), "nbf", Now.AddSeconds(30).ToUnixTimeSeconds());
        var notYetValid = With(ValidClaims(Now), "nbf", Now.AddSeconds(90).ToUnixTimeSeconds());

        (await _verifier.VerifyAsync(Sign(justExpired, GoogleKey))).Sub.Should().Be("google-sub-123");
        (await _verifier.VerifyAsync(Sign(notYetValidWithinSkew, GoogleKey))).Sub.Should().Be("google-sub-123");
        await ((Func<Task>)(() => _verifier.VerifyAsync(Sign(longExpired, GoogleKey)))).Should().ThrowAsync<GoogleTokenInvalidException>();
        await ((Func<Task>)(() => _verifier.VerifyAsync(Sign(notYetValid, GoogleKey)))).Should().ThrowAsync<GoogleTokenInvalidException>();
    }

    [Fact]
    public async Task Verify_missingExpiration_isRejected()
    {
        var claims = ValidClaims(Now);
        claims.Remove("exp");

        var act = () => _verifier.VerifyAsync(Sign(claims, GoogleKey));

        await act.Should().ThrowAsync<GoogleTokenInvalidException>();
    }

    [Fact]
    public async Task Verify_blankSubOrBlankEmail_isRejected()
    {
        foreach (var claims in new[]
                 {
                     With(ValidClaims(Now), "sub", "  "),
                     With(ValidClaims(Now), "email", ""),
                     With(ValidClaims(Now), "email", " \t"),
                 })
        {
            await ((Func<Task>)(() => _verifier.VerifyAsync(Sign(claims, GoogleKey)))).Should().ThrowAsync<GoogleTokenInvalidException>();
        }
    }

    [Fact]
    public async Task Verify_unknownKeyId_isRejected_andTheKeySourceWasAskedForThatKid()
    {
        var token = Sign(ValidClaims(Now), NewKey("rotated-key"));

        var act = () => _verifier.VerifyAsync(token);

        await act.Should().ThrowAsync<GoogleTokenInvalidException>();
        _keys.RequestedKeyIds.Should().ContainSingle().Which.Should().Be("rotated-key");
    }

    [Fact]
    public async Task Verify_keySourceFailure_isReportedAsInvalidToken_withoutLeakingTheReason()
    {
        _keys.Failure = new SigningKeysUnavailableException("Google down");

        var act = () => _verifier.VerifyAsync(Valid());

        (await act.Should().ThrowAsync<GoogleTokenInvalidException>()).Which.Message.Should().NotContain("Google down");
    }

    [Fact]
    public async Task Verify_cancelledRequest_propagatesCancellation()
    {
        using var cts = new CancellationTokenSource();
        _keys.Failure = new OperationCanceledException(cts.Token);
        await cts.CancelAsync();

        var act = () => _verifier.VerifyAsync(Valid(), cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Verify_blankFamilyName_isNull_andNamesAreTrimmed()
    {
        var claims = With(With(ValidClaims(Now), "family_name", "   "), "given_name", "  Ayşe  ");

        var profile = await _verifier.VerifyAsync(Sign(claims, GoogleKey));

        profile.LastName.Should().BeNull();
        profile.FirstName.Should().Be("Ayşe");
    }

    [Fact]
    public async Task Verify_truncationNeverSplitsASurrogatePair()
    {
        // 99 harf + 😀 (2 kod birimi): Java substring(0,100) çiftin yarısını bırakıp geçersiz UTF-16 üretirdi; burada çift düşer
        var name = new string('a', 99) + "😀";
        var claims = With(With(ValidClaims(Now), "given_name", name), "family_name", name);

        var profile = await _verifier.VerifyAsync(Sign(claims, GoogleKey));

        profile.FirstName.Should().Be(new string('a', 99));
        profile.LastName.Should().Be(new string('a', 99));
    }

    [Fact]
    public async Task Verify_emailWithoutAtSign_usesFirstCharacterAsFallbackName()
    {
        // Java email.substring(0, Math.max(1, indexOf('@'))): '@' yoksa ilk karakter
        var token = Sign(With(MinimalClaims(Now), "email", "mehmet"), GoogleKey);

        (await _verifier.VerifyAsync(token)).FirstName.Should().Be("m");
    }
}
