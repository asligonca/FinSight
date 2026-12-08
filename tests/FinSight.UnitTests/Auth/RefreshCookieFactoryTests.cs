using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Security;
using FinSight.SharedKernel.Configuration;
using FinSight.UnitTests.Support;

namespace FinSight.UnitTests.Auth;

// Java RefreshCookieFactoryTest (+ Spring ResponseCookie Set-Cookie biçimi)
public class RefreshCookieFactoryTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-07T12:00:00Z");
    private readonly RefreshCookieFactory _factory = new(TestClock.Create(Now), true, "Strict");

    [Fact]
    public void Create_setsHttpOnlySecureStrictCookieScopedToAuthPathWithRemainingLifetime()
    {
        var cookie = _factory.Create(new IssuedRefreshToken("raw-token", Now + TimeSpan.FromDays(14)));

        cookie.Name.Should().Be("refresh_token");
        cookie.Value.Should().Be("raw-token");
        cookie.HttpOnly.Should().BeTrue();
        cookie.Secure.Should().BeTrue();
        cookie.SameSite.Should().Be("Strict");
        cookie.Path.Should().Be("/api/auth");
        cookie.MaxAge.Should().Be(TimeSpan.FromDays(14));
    }

    [Fact]
    public void Create_withSecureAndSameSiteFromConfig_usesThem()
    {
        var crossSite = new RefreshCookieFactory(TestClock.Create(Now), false, "None");

        var cookie = crossSite.Create(new IssuedRefreshToken("raw-token", Now.AddSeconds(60)));

        cookie.Secure.Should().BeFalse();
        cookie.SameSite.Should().Be("None");
    }

    [Fact]
    public void Clear_expiresCookieImmediatelyWithSameAttributes()
    {
        var cookie = _factory.Clear();

        // Aynı name/path/nitelikler, aksi halde tarayıcı silmez
        cookie.Value.Should().BeEmpty();
        cookie.MaxAge.Should().Be(TimeSpan.Zero);
        cookie.Path.Should().Be("/api/auth");
        cookie.HttpOnly.Should().BeTrue();
    }

    // ---- Spring ResponseCookie.toString biçimi (OPUS-ARCH §4) ----

    [Fact]
    public void Create_setCookieHeader_matchesSpringFormatExactly()
    {
        var cookie = _factory.Create(new IssuedRefreshToken("raw-token", Now + TimeSpan.FromDays(14)));

        cookie.ToSetCookieHeader().Should().Be(
            "refresh_token=raw-token; Path=/api/auth; Max-Age=1209600; Expires=Mon, 21 Dec 2026 12:00:00 GMT; Secure; HttpOnly; SameSite=Strict");
    }

    [Fact]
    public void Clear_setCookieHeader_hasMaxAgeZeroAndEpochExpires()
    {
        _factory.Clear().ToSetCookieHeader().Should().Be(
            "refresh_token=; Path=/api/auth; Max-Age=0; Expires=Thu, 01 Jan 1970 00:00:00 GMT; Secure; HttpOnly; SameSite=Strict");
    }

    [Fact]
    public void SetCookieHeader_notSecure_omitsSecureAttribute()
    {
        var crossSite = new RefreshCookieFactory(TestClock.Create(Now), false, "None");

        crossSite.Create(new IssuedRefreshToken("t", Now.AddSeconds(60))).ToSetCookieHeader().Should().Be(
            "refresh_token=t; Path=/api/auth; Max-Age=60; Expires=Mon, 07 Dec 2026 12:01:00 GMT; HttpOnly; SameSite=None");
    }

    [Fact]
    public void Create_alreadyExpiredToken_clampsMaxAgeToZero()
    {
        // Spring: Duration negatifse ZERO
        var cookie = _factory.Create(new IssuedRefreshToken("t", Now.AddMinutes(-5)));

        cookie.MaxAge.Should().Be(TimeSpan.Zero);
        cookie.ToSetCookieHeader().Should().Contain("Max-Age=0; Expires=Thu, 01 Jan 1970 00:00:00 GMT");
    }

    [Fact]
    public void Create_fractionalLifetime_roundsMaxAgeDown_likeDurationGetSeconds()
    {
        var cookie = _factory.Create(new IssuedRefreshToken("t", Now.AddMilliseconds(90_999)));

        cookie.ToSetCookieHeader().Should().Contain("Max-Age=90;");
    }

    [Fact]
    public void FactoryFromOptions_usesSecureAndSameSiteSettings()
    {
        var factory = new RefreshCookieFactory(TestClock.Create(Now), new RefreshCookieOptions { Secure = false, SameSite = "Lax" });

        var cookie = factory.Clear();

        cookie.Secure.Should().BeFalse();
        cookie.SameSite.Should().Be("Lax");
    }

    [Theory]
    [InlineData("a b")]
    [InlineData("a;b")]
    [InlineData("a,b")]
    [InlineData("a\r\nSet-Cookie: x=y")]
    [InlineData("şifre")]
    [InlineData("a\"b")]
    [InlineData("a\\b")]
    public void Create_valueWithIllegalCharacters_isRejected_soTheHeaderCannotBeInjected(string value)
    {
        var act = () => _factory.Create(new IssuedRefreshToken(value, Now.AddMinutes(1)));

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_base64UrlTokenValue_isAccepted()
    {
        var token = new VerificationTokenGenerator().Generate();

        _factory.Create(new IssuedRefreshToken(token, Now.AddMinutes(1))).Value.Should().Be(token);
    }

    [Fact]
    public void Factory_sameSiteWithHeaderInjection_isRejected()
    {
        var act = () => new RefreshCookieFactory(TestClock.Create(Now), true, "Strict; Domain=evil.com").Clear();

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ToString_doesNotLeakTheTokenValue()
    {
        var cookie = _factory.Create(new IssuedRefreshToken("super-secret-token", Now.AddMinutes(1)));

        cookie.ToString().Should().NotContain("super-secret-token");
    }
}
