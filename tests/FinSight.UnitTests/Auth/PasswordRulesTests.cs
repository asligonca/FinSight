using FinSight.Modules.Auth.Dtos;
using FinSight.SharedKernel.Validation;

namespace FinSight.UnitTests.Auth;

public class PasswordRulesTests
{
    private sealed record Request([property: PasswordSize][property: PasswordBytes][property: PasswordCharacters] string? Password);

    private static Dictionary<string, List<string>> Validate(string? password) => ObjectValidator.Validate(new Request(password));

    [Fact]
    public void Constants_areExpected()
    {
        PasswordRules.MinLength.Should().Be(8);
        PasswordRules.MaxLength.Should().Be(72);
        PasswordRules.SizeMessage.Should().Be("Password must be between 8 and 72 characters");
        PasswordRules.BytesMessage.Should().Be("Password must be at most 72 bytes");
        PasswordRules.CharactersMessage.Should().Be("Password must contain an uppercase letter, a lowercase letter and a digit");
    }

    [Theory]
    [InlineData(7, false)]
    [InlineData(8, true)]
    [InlineData(72, true)]
    [InlineData(73, false)]
    public void Length_boundaries_inUtf16CodeUnits(int length, bool valid)
    {
        var errors = Validate("A1" + new string('a', length - 2));

        (errors.Count == 0).Should().Be(valid);
    }

    [Theory]
    [InlineData("Parolam1", true)]
    [InlineData("ŞİFREMı1", true)]
    [InlineData("parolam1", false)]
    [InlineData("PAROLAM1", false)]
    [InlineData("Parolamm", false)]
    [InlineData("12345678", false)]
    [InlineData("Parolam١", false)]
    public void UppercaseLowercaseAndDigit_areRequired(string password, bool valid)
    {
        PasswordRules.IsValid(password).Should().Be(valid);
        if (valid)
        {
            Validate(password).Should().BeEmpty();
        }
        else
        {
            Validate(password)["password"].Should().Equal(PasswordRules.CharactersMessage);
        }
    }

    [Fact]
    public void Null_isValid_notBlankChecksItSeparately()
    {
        Validate(null).Should().BeEmpty();
    }

    [Fact]
    public void Message_isTheSizeMessage()
    {
        Validate("kisa")["password"].Should().Equal("Password must be between 8 and 72 characters");
    }

    [Fact]
    public void MultiByteCharacters_exceedingTheBcryptByteLimit_areRejectedWithTheByteMessage()
    {
        Validate("A1" + new string('ş', 35)).Should().BeEmpty();
        Validate(new string('ş', 37))["password"].Should().Equal("Password must be at most 72 bytes");
        Validate(new string('ş', 73))["password"].Should().Equal(PasswordRules.SizeMessage);
        Validate(new string('ş', 7))["password"].Should().Equal(PasswordRules.SizeMessage);
    }

    [Fact]
    public void Emoji_countAs4BytesAnd2CharsEach()
    {
        Validate(string.Concat(Enumerable.Repeat("😀", 17)) + "Aa1").Should().BeEmpty();
        Validate(string.Concat(Enumerable.Repeat("😀", 19)))["password"].Should().Equal(PasswordRules.BytesMessage);
    }

    [Fact]
    public void Utf8ByteCount_countsBytes()
    {
        PasswordRules.Utf8ByteCount("abc").Should().Be(3);
        PasswordRules.Utf8ByteCount("şğ").Should().Be(4);
    }
}
