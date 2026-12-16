using System.Text;
using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Auth.Dtos;

public static class PasswordRules
{
    public const int MinLength = 8;
    public const int MaxLength = 72;
    public const string SizeMessage = "Password must be between 8 and 72 characters";

    public const string BytesMessage = "Password must be at most 72 bytes";

    public const string DigitMessage = "Password must contain at least one digit";

    public const int MaxUtf8Bytes = 72;

    public static int Utf8ByteCount(string password) => Encoding.UTF8.GetByteCount(password);

    public static bool IsLengthValid(string password) => password.Length >= MinLength && password.Length <= MaxLength;

    public static bool IsByteLimitValid(string password) => !IsLengthValid(password) || Utf8ByteCount(password) <= MaxUtf8Bytes;

    public static bool IsValid(string password) => IsLengthValid(password) && IsByteLimitValid(password) && HasDigit(password);

    public static bool HasDigit(string password) => password.Any(char.IsAsciiDigit);
}

public sealed class PasswordSizeAttribute() : FieldRuleAttribute(PasswordRules.SizeMessage)
{
    public override bool IsValid(object? value) => value is not string s || PasswordRules.IsLengthValid(s);
}

public sealed class PasswordBytesAttribute() : FieldRuleAttribute(PasswordRules.BytesMessage)
{
    public override bool IsValid(object? value) => value is not string s || PasswordRules.IsByteLimitValid(s);
}

public sealed class PasswordDigitAttribute() : FieldRuleAttribute(PasswordRules.DigitMessage)
{
    public override bool IsValid(object? value)
        => value is not string s || !PasswordRules.IsLengthValid(s) || !PasswordRules.IsByteLimitValid(s) || PasswordRules.HasDigit(s);
}
