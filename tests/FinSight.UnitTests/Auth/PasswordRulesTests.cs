using FinSight.Modules.Auth.Dtos;
using FinSight.SharedKernel.Validation;

namespace FinSight.UnitTests.Auth;

// Java PasswordRules + karar #1 (72 BAYT)
public class PasswordRulesTests
{
    private sealed record Request([property: PasswordSize] string? Password);

    private static Dictionary<string, List<string>> Validate(string? password) => ObjectValidator.Validate(new Request(password));

    [Fact]
    public void Constants_matchJava()
    {
        PasswordRules.MinLength.Should().Be(15);
        PasswordRules.MaxLength.Should().Be(72);
        PasswordRules.SizeMessage.Should().Be("Password must be between 15 and 72 characters");
    }

    [Theory]
    [InlineData(14, false)]
    [InlineData(15, true)]
    [InlineData(72, true)]
    [InlineData(73, false)]
    public void Length_boundaries_inUtf16CodeUnits(int length, bool valid)
    {
        var errors = Validate(new string('a', length));

        (errors.Count == 0).Should().Be(valid);
    }

    [Fact]
    public void Null_isValid_notBlankChecksItSeparately()
    {
        Validate(null).Should().BeEmpty();
    }

    [Fact]
    public void Message_isTheJavaSizeMessage()
    {
        Validate("kisa")["password"].Should().Equal("Password must be between 15 and 72 characters");
    }

    // Karar #1: 72 karakter ama > 72 bayt aynı mesajla reddedilir
    [Fact]
    public void MultiByteCharacters_exceedingTheBcryptByteLimit_areRejectedWithTheSameMessage()
    {
        // 36 "ş" = 36 karakter (15-72 aralığında) ama 72 bayt: sınırda GEÇERLİ
        Validate(new string('ş', 36)).Should().BeEmpty();
        // 37 "ş" = 74 bayt: karakter sayısı geçerli, bayt sayısı değil
        Validate(new string('ş', 37))["password"].Should().Equal(PasswordRules.SizeMessage);
    }

    [Fact]
    public void Emoji_countAs4BytesAnd2CharsEach()
    {
        // 18 emoji = 36 kod birimi, 72 bayt -> geçerli; 19 emoji = 76 bayt -> geçersiz
        Validate(string.Concat(Enumerable.Repeat("😀", 18))).Should().BeEmpty();
        Validate(string.Concat(Enumerable.Repeat("😀", 19))).Should().ContainKey("password");
    }

    [Fact]
    public void Utf8ByteCount_countsBytes()
    {
        PasswordRules.Utf8ByteCount("abc").Should().Be(3);
        PasswordRules.Utf8ByteCount("şğ").Should().Be(4);
    }
}
