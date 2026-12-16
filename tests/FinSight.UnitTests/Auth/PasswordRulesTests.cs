using FinSight.Modules.Auth.Dtos;
using FinSight.SharedKernel.Validation;

namespace FinSight.UnitTests.Auth;

public class PasswordRulesTests
{
    private sealed record Request([property: PasswordSize][property: PasswordBytes][property: PasswordDigit] string? Password);

    private static Dictionary<string, List<string>> Validate(string? password) => ObjectValidator.Validate(new Request(password));

    [Fact]
    public void Constants_areExpected()
    {
        PasswordRules.MinLength.Should().Be(8);
        PasswordRules.MaxLength.Should().Be(72);
        PasswordRules.SizeMessage.Should().Be("Password must be between 8 and 72 characters");
        PasswordRules.BytesMessage.Should().Be("Password must be at most 72 bytes");
        PasswordRules.DigitMessage.Should().Be("Password must contain at least one digit");
    }

    [Theory]
    [InlineData(7, false)]
    [InlineData(8, true)]
    [InlineData(72, true)]
    [InlineData(73, false)]
    public void Length_boundaries_inUtf16CodeUnits(int length, bool valid)
    {
        var errors = Validate("1" + new string('a', length - 1));

        (errors.Count == 0).Should().Be(valid);
    }

    [Theory]
    [InlineData("parolam1", true)]
    [InlineData("12345678", true)]
    [InlineData("parolamm", false)]
    [InlineData("PAROLAM!", false)]
    [InlineData("parolam١", false)]
    public void Digit_isRequired(string password, bool valid)
    {
        PasswordRules.IsValid(password).Should().Be(valid);
        if (valid)
        {
            Validate(password).Should().BeEmpty();
        }
        else
        {
            Validate(password)["password"].Should().Equal(PasswordRules.DigitMessage);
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
        Validate("12" + new string('ş', 35)).Should().BeEmpty();
        Validate(new string('ş', 37))["password"].Should().Equal("Password must be at most 72 bytes");
        Validate(new string('ş', 73))["password"].Should().Equal(PasswordRules.SizeMessage);
        Validate(new string('ş', 7))["password"].Should().Equal(PasswordRules.SizeMessage);
    }

    [Fact]
    public void Emoji_countAs4BytesAnd2CharsEach()
    {
        Validate(string.Concat(Enumerable.Repeat("😀", 17)) + "1").Should().BeEmpty();
        Validate(string.Concat(Enumerable.Repeat("😀", 19)))["password"].Should().Equal(PasswordRules.BytesMessage);
    }

    [Fact]
    public void Utf8ByteCount_countsBytes()
    {
        PasswordRules.Utf8ByteCount("abc").Should().Be(3);
        PasswordRules.Utf8ByteCount("şğ").Should().Be(4);
    }
}
