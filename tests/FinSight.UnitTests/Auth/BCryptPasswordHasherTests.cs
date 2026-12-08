using System.Text.RegularExpressions;
using FinSight.Modules.Auth.Security;

namespace FinSight.UnitTests.Auth;

public class BCryptPasswordHasherTests
{
    private readonly BCryptPasswordHasher _hasher = new();

    [Fact]
    public void Hash_producesSpringCompatible2aHashWithWorkFactor10()
    {
        var hash = _hasher.Hash("correct horse battery");

        Regex.IsMatch(hash, @"^\$2a\$10\$[./0-9A-Za-z]{53}$").Should().BeTrue();
        hash.Should().HaveLength(60);
    }

    [Fact]
    public void Hash_sameInputTwice_usesDifferentSalts()
    {
        _hasher.Hash("correct horse battery").Should().NotBe(_hasher.Hash("correct horse battery"));
    }

    [Fact]
    public void Verify_roundTrip_trueForTheSamePassword_falseForAnother()
    {
        var hash = _hasher.Hash("correct horse battery");

        _hasher.Verify("correct horse battery", hash).Should().BeTrue();
        _hasher.Verify("correct horse batterY", hash).Should().BeFalse();
        _hasher.Verify("", hash).Should().BeFalse();
    }

    // Spring BCryptPasswordEncoder'ın (jBCrypt/OpenBSD) ürettiği hash'ler: Java ile yazılmış mevcut kullanıcılar giriş yapabilmeli
    [Theory]
    [InlineData("U*U", "$2a$05$CCCCCCCCCCCCCCCCCCCCC.E5YPO9kmyuRGyh0XouQYb4YMJKvyOeW")]
    [InlineData("U*U*", "$2a$05$CCCCCCCCCCCCCCCCCCCCC.VGOzA784oUp/Z0DY336zx7pLYAy0lwK")]
    [InlineData("U*U*U", "$2a$05$XXXXXXXXXXXXXXXXXXXXXOAcXxm9kjPGEMsLznoKqmqw7tc8WCx4a")]
    [InlineData("", "$2a$05$CCCCCCCCCCCCCCCCCCCCC.7uG0VCzI2bS7j6ymqJi9CdcdxiRTWNy")]
    public void Verify_knownReferenceHashes_matchTheJavaImplementation(string password, string hash)
    {
        _hasher.Verify(password, hash).Should().BeTrue();
    }

    [Theory]
    [InlineData("$2y$05$CCCCCCCCCCCCCCCCCCCCC.E5YPO9kmyuRGyh0XouQYb4YMJKvyOeW")]   // $2y$ Spring'de geçerli, aynı algoritma
    [InlineData("$2b$05$CCCCCCCCCCCCCCCCCCCCC.E5YPO9kmyuRGyh0XouQYb4YMJKvyOeW")]
    public void Verify_2yAnd2bPrefixes_areAcceptedLikeSpring(string hash)
    {
        _hasher.Verify("U*U", hash).Should().BeTrue();
    }

    [Fact]
    public void Verify_turkishPassword_roundTripsAsUtf8()
    {
        var hash = _hasher.Hash("şifreÇöğüİı-1234567");

        _hasher.Verify("şifreÇöğüİı-1234567", hash).Should().BeTrue();
        _hasher.Verify("sifreCogui-1234567", hash).Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-hash")]
    [InlineData("$2a$10$tooshort")]
    [InlineData("$1$salt$hash")]
    [InlineData("$2a$10$N9qo8uLOickgx2ZMRZoMyeIjZAgcfl7p92ldGxad68LJZdL17lhW!")]   // izin verilmeyen karakter
    public void Verify_malformedHash_isFalse_withoutThrowing(string hash)
    {
        _hasher.Verify("whatever-password-1234", hash).Should().BeFalse();
    }

    // ---- karar #1: 72 BAYT (UTF-8) sınırı ----

    [Fact]
    public void Hash_exactly72Bytes_isAccepted_and73BytesIsRejected()
    {
        var at72 = new string('a', 72);
        _hasher.Verify(at72, _hasher.Hash(at72)).Should().BeTrue();

        var act = () => _hasher.Hash(new string('a', 73));

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Hash_fewCharactersButMoreThan72Utf8Bytes_isRejected()
    {
        // 40 karakter ama 80 bayt ("ş" = 2 bayt): karakter sayısı 15-72 arasında olsa da BCrypt sonunu yok sayardı
        var act = () => _hasher.Hash(new string('ş', 40));

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Verify_passwordLongerThan72Bytes_isFalse_evenIfTheFirst72BytesMatch()
    {
        var hash = _hasher.Hash(new string('a', 72));

        // BCrypt'in kendi davranışı olan "kes ve eşleştir" kapalı: sonu farklı şifre eşleşmez
        _hasher.Verify(new string('a', 72) + "SONRAKİ", hash).Should().BeFalse();
    }

    [Fact]
    public void Verify_nullPassword_throws()
    {
        var act = () => _hasher.Verify(null!, "$2a$05$CCCCCCCCCCCCCCCCCCCCC.E5YPO9kmyuRGyh0XouQYb4YMJKvyOeW");

        act.Should().Throw<ArgumentNullException>();
    }

    // ---- sahte hash ile timing koruması ----

    [Fact]
    public void Verify_withoutHash_isFalse_andSpendsTheTimeOfARealBcryptVerification()
    {
        // Süre karşılaştırması CI'da gürültülü olabilir: yalnız "bir BCrypt doğrulaması kadar iş yapıldı"yı (>= ~birkaç ms) denetleriz;
        // BCrypt work factor 10 tipik olarak 40-100 ms sürer, atlanmış doğrulama mikrosaniyede biter.
        _hasher.Verify("warm-up-password-123", null);   // JIT ısınması

        var started = System.Diagnostics.Stopwatch.StartNew();
        var result = _hasher.Verify("some-password-1234567", null);
        started.Stop();

        result.Should().BeFalse();
        started.Elapsed.Should().BeGreaterThan(TimeSpan.FromMilliseconds(10));
    }

    [Fact]
    public void Verify_withoutHash_neverMatchesAnyPassword_evenTheOneTheDummyHashWasMadeFrom()
    {
        // Sahte hash rastgele bir şifreden üretilir, ama hash == null her zaman false döner (sonuç atılır)
        var hasher = new BCryptPasswordHasher();

        for (var i = 0; i < 3; i++)
        {
            hasher.Verify($"candidate-password-{i}", null).Should().BeFalse();
        }
    }
}
