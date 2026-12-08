using System.Text.RegularExpressions;
using FinSight.Modules.Auth.Security;

namespace FinSight.UnitTests.Auth;

// Java VerificationTokenGeneratorTest
public class VerificationTokenGeneratorTests
{
    // Resmi SHA-256 test değeri (NIST): SHA-256("abc"). Elle yazıldı, kodla hesaplatılmadı.
    private const string AbcSha256 = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    // Base64URL alfabesi: harf, rakam, '-' ve '_'. '+', '/' ve '=' yok.
    private const string UrlSafe = "^[A-Za-z0-9_-]+$";

    // Bağımlılığı yok (DB yok, saat yok) -> düz new
    private readonly VerificationTokenGenerator _generator = new();

    [Fact]
    public void Generate_returns43CharUrlSafeToken()
    {
        var token = _generator.Generate();

        token.Should().HaveLength(43);
        Regex.IsMatch(token, UrlSafe).Should().BeTrue();
    }

    [Fact]
    public void Generate_calledTwice_returnsDifferentTokens()
    {
        var first = _generator.Generate();
        var second = _generator.Generate();

        first.Should().NotBe(second);
    }

    [Fact]
    public void Hash_knownInput_returnsExpectedSha256Hex()
    {
        _generator.Hash("abc").Should().Be(AbcSha256);
    }

    [Fact]
    public void Hash_sameInputTwice_returnsSameHash()
    {
        var rawToken = _generator.Generate();

        var first = _generator.Hash(rawToken);
        var second = _generator.Hash(rawToken);

        first.Should().Be(second);
        first.Should().HaveLength(64);
    }

    [Fact]
    public void Hash_null_throwsNullReferenceEquivalent()
    {
        // Java NullPointerException("rawToken zorunlu") -> ArgumentNullException, aynı mesaj
        var act = () => _generator.Hash(null!);

        act.Should().Throw<ArgumentNullException>().WithParameterName("rawToken").WithMessage("rawToken zorunlu*");
    }

    // Java'da yok: Spring ile birebir parmak izi için hex KÜÇÜK harf (HexFormat.of()) ve UTF-8 olmalı
    [Fact]
    public void Hash_isLowercaseHexOfTheUtf8Bytes()
    {
        var hash = _generator.Hash("şifre");

        Regex.IsMatch(hash, "^[0-9a-f]{64}$").Should().BeTrue();
        hash.Should().Be(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("şifre"u8.ToArray())));
    }
}
